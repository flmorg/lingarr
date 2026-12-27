using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Lingarr.Contracts.Exceptions;
using Lingarr.Contracts.Models.Batch;
using Lingarr.Core.Configuration;
using Lingarr.Server.Exceptions;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Services;
using Lingarr.Server.Services.Translation;
using Microsoft.Extensions.Logging;
using Moq;
using Moq.Protected;
using Xunit;

namespace Lingarr.Server.Tests.Services.Translation;

public class LocalAiServiceTests
{
    private const string GenerateEndpoint = "http://localhost:11434/api/generate";
    private const string ChatEndpoint = "http://localhost:11434/v1/chat/completions";

    /// <summary>
    /// A response where the model left an unescaped quote inside a translated line, the failure
    /// mode reported in issue #456 for small local models such as gemma4:e4b.
    /// </summary>
    private const string MalformedJson =
        "[{\"position\":1,\"line\":\"Hola\"},{\"position\":2,\"line\":\"Él dijo \"adiós\" y se fue\"}]";

    private const string ValidJson =
        "[{\"position\":1,\"line\":\"Hola\"},{\"position\":2,\"line\":\"Mundo\"}]";

    private readonly Mock<ISettingService> _settingsMock;
    private readonly Mock<ILogger<LocalAiService>> _loggerMock;
    private readonly Mock<HttpMessageHandler> _httpMessageHandlerMock;
    private readonly LocalAiService _service;

    public LocalAiServiceTests()
    {
        _settingsMock = new Mock<ISettingService>();
        _loggerMock = new Mock<ILogger<LocalAiService>>();
        _httpMessageHandlerMock = new Mock<HttpMessageHandler>();

        _settingsMock.Setup(settingService => settingService.GetEncryptedSetting(It.IsAny<string>()))
            .ReturnsAsync(string.Empty);

        _service = new LocalAiService(
            _settingsMock.Object,
            new HttpClient(_httpMessageHandlerMock.Object),
            _loggerMock.Object,
            new LanguageCodeService(),
            new RequestTemplateService());
    }

    [Fact]
    public async Task TranslateBatchAsync_ShouldRetry_WhenGenerateApiReturnsMalformedJson()
    {
        // Arrange
        UseSettings(GenerateEndpoint);
        SetupResponseSequence(GenerateResponse(MalformedJson), GenerateResponse(ValidJson));

        // Act
        var result = await _service.TranslateBatchAsync(Batch(), "en", "es", CancellationToken.None);

        // Assert
        Assert.Equal(2, result.Count);
        Assert.Equal("Hola", result[1]);
        Assert.Equal("Mundo", result[2]);
        VerifyRequestsSent(2);
        VerifyWarningLogged("returned an unparsable response", Times.Once());
    }

    [Fact]
    public async Task TranslateBatchAsync_ShouldRetry_WhenTranslationHasNoLine()
    {
        // Arrange
        UseSettings(GenerateEndpoint);
        SetupResponseSequence(
            GenerateResponse("[{\"position\":1,\"line\":\"Hola\"},{\"position\":2}]"),
            GenerateResponse(ValidJson));

        // Act
        var result = await _service.TranslateBatchAsync(Batch(), "en", "es", CancellationToken.None);

        // Assert
        Assert.Equal("Mundo", result[2]);
        VerifyRequestsSent(2);
        VerifyWarningLogged("returned an unparsable response", Times.Once());
    }

    [Fact]
    public async Task TranslateBatchAsync_ShouldRetry_WhenResponseIsMissingPositions()
    {
        // Arrange
        UseSettings(GenerateEndpoint);
        SetupResponseSequence(
            GenerateResponse("[{\"position\":1,\"line\":\"Hola mundo\"}]"),
            GenerateResponse(ValidJson));

        // Act
        var result = await _service.TranslateBatchAsync(Batch(), "en", "es", CancellationToken.None);

        // Assert
        Assert.Equal("Mundo", result[2]);
        VerifyRequestsSent(2);
    }

    [Fact]
    public async Task TranslateBatchAsync_ShouldRetryMissingPositionsWithContext_WhenResponseIsPartial()
    {
        UseSettings(ChatEndpoint);
        List<BatchSubtitleItem> batch = Enumerable.Range(1, 20)
            .Select(position => new BatchSubtitleItem { Position = position, Line = $"source {position}." })
            .ToList();
        Queue<HttpResponseMessage> responses = new([
            ChatResponse(Translations(Enumerable.Range(1, 20).Where(position => position != 15), "first")),
            ChatResponse(Translations(Enumerable.Range(10, 11), "second"))
        ]);
        List<string> requestBodies = CaptureRequestBodies(() => responses.Dequeue());

        Dictionary<int, string> result = await _service.TranslateBatchAsync(batch, "en", "es", CancellationToken.None);

        Assert.Equal(20, result.Count);
        Assert.Equal("first 14", result[14]);
        Assert.Equal("second 15", result[15]);
        Assert.Equal(2, requestBodies.Count);
        Assert.DoesNotContain("source 9.", requestBodies[1]);
        Assert.Contains("source 10.", requestBodies[1]);
        Assert.Contains("source 20.", requestBodies[1]);
    }

    [Fact]
    public async Task TranslateBatchAsync_ShouldThrow_WhenGenerateApiKeepsReturningMalformedJson()
    {
        // Arrange
        UseSettings(GenerateEndpoint);
        SetupResponse(() => GenerateResponse(MalformedJson));

        // Act
        var exception = await Assert.ThrowsAsync<TranslationException>(
            () => _service.TranslateBatchAsync(Batch(), "en", "es", CancellationToken.None));

        // Assert
        Assert.Contains("Retry limit reached", exception.Message);
        Assert.IsType<TranslationParseException>(exception.InnerException);
        VerifyRequestsSent(3); // MaxRetries
    }

    [Fact]
    public async Task TranslateBatchAsync_ShouldRetryStructuredOutput_WhenChatApiReturnsMalformedJson()
    {
        // Arrange
        UseSettings(ChatEndpoint);
        SetupResponseSequence(
            ChatResponse(MalformedJson),
            ChatResponse("{\"translations\":" + ValidJson + "}"));

        // Act
        var result = await _service.TranslateBatchAsync(Batch(), "en", "es", CancellationToken.None);

        // Assert
        Assert.Equal(2, result.Count);
        Assert.Equal("Mundo", result[2]);
        VerifyRequestsSent(2);
        VerifyWarningLogged("returned an unparsable response", Times.Once());
    }

    [Fact]
    public async Task TranslateBatchAsync_ShouldRetry_WhenRequestTimesOut()
    {
        UseSettings(ChatEndpoint);
        _httpMessageHandlerMock.Protected()
            .SetupSequence<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .ThrowsAsync(new TaskCanceledException("timeout", new TimeoutException()))
            .ReturnsAsync(ChatResponse("{\"translations\":" + ValidJson + "}"));

        Dictionary<int, string> result = await _service.TranslateBatchAsync(Batch(), "en", "es", CancellationToken.None);

        Assert.Equal("Mundo", result[2]);
        VerifyRequestsSent(2);
    }

    [Fact]
    public async Task TranslateBatchAsync_ShouldRetry_WhenConnectionDrops()
    {
        UseSettings(ChatEndpoint);
        _httpMessageHandlerMock.Protected()
            .SetupSequence<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("The response ended prematurely."))
            .ReturnsAsync(ChatResponse("{\"translations\":" + ValidJson + "}"));

        Dictionary<int, string> result = await _service.TranslateBatchAsync(Batch(), "en", "es", CancellationToken.None);

        Assert.Equal("Mundo", result[2]);
        VerifyRequestsSent(2);
    }

    [Fact]
    public async Task TranslateBatchAsync_ShouldThrow_WhenConnectionKeepsDropping()
    {
        UseSettings(ChatEndpoint);
        _httpMessageHandlerMock.Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("The response ended prematurely."));

        TranslationException exception = await Assert.ThrowsAsync<TranslationException>(
            () => _service.TranslateBatchAsync(Batch(), "en", "es", CancellationToken.None));

        Assert.Contains("connection failures", exception.Message);
        VerifyRequestsSent(3);
    }

    [Fact]
    public async Task CompleteLinesAsync_ShouldUseProofreadModel_WhenConfigured()
    {
        UseSettings(ChatEndpoint, proofreadModel: "proofreader");
        List<string> requestBodies = CaptureRequestBodies(() => ChatResponse("{\"translations\":" + ValidJson + "}"));

        await _service.TranslateBatchAsync(Batch(), "en", "es", CancellationToken.None);
        await _service.CompleteLinesAsync("Fix", "[]", "en", "es", CancellationToken.None);

        Assert.Contains("gemma4:e4b", requestBodies[0]);
        Assert.Contains("proofreader", requestBodies[1]);
        Assert.DoesNotContain("gemma4:e4b", requestBodies[1]);
    }

    [Fact]
    public async Task TranslateBatchAsync_ShouldSplitBatch_WhenResponseIsUnparsable()
    {
        UseSettings(ChatEndpoint);
        List<BatchSubtitleItem> batch = Enumerable.Range(1, 5)
            .Select(position => new BatchSubtitleItem { Position = position, Line = $"source {position}." })
            .ToList();
        Queue<HttpResponseMessage> responses = new([
            ChatResponse(MalformedJson),
            ChatResponse(Translations(Enumerable.Range(1, 3), "first")),
            ChatResponse(Translations(Enumerable.Range(4, 2), "second"))
        ]);
        List<string> requestBodies = CaptureRequestBodies(() => responses.Dequeue());

        Dictionary<int, string> result = await _service.TranslateBatchAsync(batch, "en", "es", CancellationToken.None);

        Assert.Equal(5, result.Count);
        Assert.Equal("first 3", result[3]);
        Assert.Equal("second 4", result[4]);
        Assert.Equal(3, requestBodies.Count);
        Assert.DoesNotContain("source 4.", requestBodies[1]);
        Assert.DoesNotContain("source 3.", requestBodies[2]);
    }

    [Fact]
    public async Task TranslateBatchAsync_ShouldNotRetry_WhenRequestFailsWithNonRetryableStatus()
    {
        // Arrange
        UseSettings(GenerateEndpoint);
        SetupResponse(() => new HttpResponseMessage
        {
            StatusCode = HttpStatusCode.BadRequest,
            Content = new StringContent("{\"error\":\"model not found\"}", Encoding.UTF8, "application/json")
        });

        // Act
        var exception = await Assert.ThrowsAsync<TranslationException>(
            () => _service.TranslateBatchAsync(Batch(), "en", "es", CancellationToken.None));

        // Assert
        Assert.Contains("Unexpected error", exception.Message);
        VerifyRequestsSent(1);
    }

    [Fact]
    public async Task TranslateBatchAsync_ShouldSendTargetLanguageInSchema_WhenStructuredOutputEnabled()
    {
        // Arrange
        UseSettings(ChatEndpoint);
        var requestBodies = CaptureRequestBodies(() => ChatResponse("{\"translations\":" + ValidJson + "}"));

        // Act
        var result = await _service.TranslateBatchAsync(Batch(), "en", "es", CancellationToken.None);

        // Assert
        Assert.Equal("Mundo", result[2]);
        var request = Assert.Single(requestBodies);
        using var body = JsonDocument.Parse(request);
        var lineSchema = body.RootElement
            .GetProperty("response_format")
            .GetProperty("json_schema")
            .GetProperty("schema")
            .GetProperty("properties")
            .GetProperty("translations")
            .GetProperty("items")
            .GetProperty("properties")
            .GetProperty("line");
        Assert.Equal("Subtitle text translated into Spanish", lineSchema.GetProperty("description").GetString());
    }

    [Fact]
    public async Task TranslateBatchAsync_ShouldSkipStructuredOutput_WhenStructuredOutputDisabled()
    {
        // Arrange
        UseSettings(ChatEndpoint, structuredOutput: "false");
        var requestBodies = CaptureRequestBodies(() => ChatResponse(ValidJson));

        // Act
        var result = await _service.TranslateBatchAsync(Batch(), "en", "es", CancellationToken.None);

        // Assert
        Assert.Equal("Mundo", result[2]);
        var request = Assert.Single(requestBodies);
        using var body = JsonDocument.Parse(request);
        Assert.False(body.RootElement.TryGetProperty("response_format", out _));
    }

    [Fact]
    public async Task TranslateBatchAsync_ShouldRetryLines_WhenSourceDoesNotMatchPosition()
    {
        UseSettings(ChatEndpoint);
        SetupResponseSequence(
            ChatResponse(SourcedTranslations((1, "<i>hello!</i>", "Hola"), (2, "Hello", "Hola"))),
            ChatResponse(SourcedTranslations((1, "Hello", "Buenas"), (2, "World", "Mundo"))));

        Dictionary<int, string> result = await _service.TranslateBatchAsync(Batch(), "en", "es", CancellationToken.None);

        Assert.Equal("Hola", result[1]);
        Assert.Equal("Mundo", result[2]);
        VerifyRequestsSent(2);
    }

    [Fact]
    public async Task TranslateBatchAsync_ShouldAcceptMismatchedSource_WhenLastAttemptIsReached()
    {
        UseSettings(ChatEndpoint);
        SetupResponse(() => ChatResponse(SourcedTranslations((1, "Hello", "Hola"), (2, "Wrld", "Mundo"))));

        Dictionary<int, string> result = await _service.TranslateBatchAsync(Batch(), "en", "es", CancellationToken.None);

        Assert.Equal("Mundo", result[2]);
        VerifyRequestsSent(3);
    }

    [Fact]
    public async Task TranslateBatchAsync_ShouldRequestSourceBeforeLine_WhenStructuredOutputEnabled()
    {
        UseSettings(ChatEndpoint);
        List<string> requestBodies = CaptureRequestBodies(() => ChatResponse("{\"translations\":" + ValidJson + "}"));

        await _service.TranslateBatchAsync(Batch(), "en", "es", CancellationToken.None);

        using JsonDocument body = JsonDocument.Parse(Assert.Single(requestBodies));
        JsonElement items = body.RootElement
            .GetProperty("response_format")
            .GetProperty("json_schema")
            .GetProperty("schema")
            .GetProperty("properties")
            .GetProperty("translations")
            .GetProperty("items");
        string[] expected = ["position", "source", "line"];
        Assert.Equal(expected, items.GetProperty("properties").EnumerateObject().Select(property => property.Name));
        Assert.Equal(expected, items.GetProperty("required").EnumerateArray().Select(name => name.GetString()));
    }

    [Fact]
    public async Task TranslateBatchAsync_ShouldRequestExactLineCount_WhenStructuredOutputEnabled()
    {
        UseSettings(ChatEndpoint);
        List<string> requestBodies = CaptureRequestBodies(() => ChatResponse("{\"translations\":" + ValidJson + "}"));

        await _service.TranslateBatchAsync(Batch(), "en", "es", CancellationToken.None);

        using JsonDocument body = JsonDocument.Parse(Assert.Single(requestBodies));
        JsonElement translations = body.RootElement
            .GetProperty("response_format")
            .GetProperty("json_schema")
            .GetProperty("schema")
            .GetProperty("properties")
            .GetProperty("translations");
        Assert.Equal(2, translations.GetProperty("minItems").GetInt32());
        Assert.Equal(2, translations.GetProperty("maxItems").GetInt32());
    }

    [Theory]
    [InlineData("Hola} {,", "Hola")]
    [InlineData("Hola}\n{,", "Hola")]
    [InlineData("Hola, {amigo", "Hola, {amigo")]
    [InlineData("¡Hola!", "¡Hola!")]
    public async Task TranslateBatchAsync_ShouldStripJsonResidue_WhenSourceHasNoBraces(string line, string expected)
    {
        UseSettings(ChatEndpoint);
        SetupResponse(() => ChatResponse(SourcedTranslations((1, "Hello", line), (2, "World", "Mundo"))));

        Dictionary<int, string> result = await _service.TranslateBatchAsync(Batch(), "en", "es", CancellationToken.None);

        Assert.Equal(expected, result[1]);
        Assert.Equal("Mundo", result[2]);
    }

    private static string SourcedTranslations(params (int Position, string Source, string Line)[] items) =>
        JsonSerializer.Serialize(new
        {
            translations = items.Select(item => new { position = item.Position, source = item.Source, line = item.Line })
        });

    private static string Translations(IEnumerable<int> positions, string prefix) =>
        JsonSerializer.Serialize(new
        {
            translations = positions.Select(position => new { position, line = $"{prefix} {position}" })
        });

    private static List<BatchSubtitleItem> Batch() =>
    [
        new() { Position = 1, Line = "Hello" },
        new() { Position = 2, Line = "World" }
    ];

    private static HttpResponseMessage GenerateResponse(string translatedJson) =>
        JsonResponse(new { model = "gemma4:e4b", response = translatedJson, done = true });

    private static HttpResponseMessage ChatResponse(string translatedJson) =>
        JsonResponse(new { choices = new[] { new { message = new { content = translatedJson } } } });

    private static HttpResponseMessage JsonResponse(object body) => new()
    {
        StatusCode = HttpStatusCode.OK,
        Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
    };

    private void UseSettings(string endpoint, string structuredOutput = "true", string proofreadModel = "")
    {
        var settings = new Dictionary<string, string>
        {
            { SettingKeys.Translation.LocalAi.Model, "gemma4:e4b" },
            { SettingKeys.Translation.LocalAi.Endpoint, endpoint },
            { SettingKeys.Translation.ProofreadModel, proofreadModel },
            { SettingKeys.Translation.LocalAi.ChatRequestTemplate, "" },
            { SettingKeys.Translation.LocalAi.GenerateRequestTemplate, "" },
            { SettingKeys.Translation.LocalAi.StructuredOutput, structuredOutput },
            { SettingKeys.Translation.AiPrompt, "Translate from {sourceLanguage} to {targetLanguage}" },
            { SettingKeys.Translation.AiUserPrompt, "{lineToTranslate}" },
            { SettingKeys.Translation.RequestTimeout, "5" },
            { SettingKeys.Translation.MaxRetries, "3" },
            { SettingKeys.Translation.RetryDelay, "0" }, // No delay to keep the tests fast
            { SettingKeys.Translation.RetryDelayMultiplier, "1" },
            { SettingKeys.Translation.LanguageCodeFormat, "false" }
        };

        _settingsMock.Setup(settingService => settingService.GetSettings(It.IsAny<IEnumerable<string>>()))
            .ReturnsAsync(settings);
    }

    /// <summary>
    /// Answers every request with a freshly built response, so an attempt never reads content
    /// that a previous attempt already consumed.
    /// </summary>
    private void SetupResponse(Func<HttpResponseMessage> responseFactory)
    {
        _httpMessageHandlerMock.Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .Returns(() => Task.FromResult(responseFactory()));
    }

    private List<string> CaptureRequestBodies(Func<HttpResponseMessage> responseFactory)
    {
        var requestBodies = new List<string>();
        _httpMessageHandlerMock.Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .Callback<HttpRequestMessage, CancellationToken>((request, _) =>
                requestBodies.Add(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult()))
            .Returns(() => Task.FromResult(responseFactory()));
        return requestBodies;
    }

    private void SetupResponseSequence(params HttpResponseMessage[] responses)
    {
        var sequence = _httpMessageHandlerMock.Protected()
            .SetupSequence<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>());

        foreach (var response in responses)
        {
            sequence = sequence.ReturnsAsync(response);
        }
    }

    private void VerifyRequestsSent(int count)
    {
        _httpMessageHandlerMock.Protected().Verify(
            "SendAsync",
            Times.Exactly(count),
            ItExpr.IsAny<HttpRequestMessage>(),
            ItExpr.IsAny<CancellationToken>());
    }

    private void VerifyWarningLogged(string message, Times times)
    {
        _loggerMock.Verify(
            logger => logger.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((value, _) => value.ToString()!.Contains(message)),
                It.IsAny<Exception>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            times);
    }
}
