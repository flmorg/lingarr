using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Lingarr.Contracts.Exceptions;
using Lingarr.Contracts.Models;
using Lingarr.Contracts.Models.Batch;
using Lingarr.Contracts.Translation;
using Lingarr.Core.Configuration;
using Lingarr.Server.Exceptions;
using Lingarr.Server.Extensions;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Models;

namespace Lingarr.Server.Services.Translation.Base;

public abstract class OpenAiCompatibleService : BaseLanguageService, ITranslationService, IBatchTranslationService, IProofreadService
{
    private string? _model;
    private string? _apiKey;
    private string? _requestTemplate;
    private readonly HttpClient _httpClient;
    private readonly IRequestTemplateService _requestTemplateService;
    private bool _initialized;
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private int _maxRetries;
    private TimeSpan _retryDelay;
    private int _retryDelayMultiplier;

    protected OpenAiCompatibleService(
        ISettingService settings,
        ILogger logger,
        LanguageCodeService languageCodeService,
        IRequestTemplateService requestTemplateService,
        HttpClient httpClient)
        : base(settings, logger, languageCodeService)
    {
        _httpClient = httpClient;
        _requestTemplateService = requestTemplateService;
    }

    protected abstract string ProviderName { get; }
    protected abstract string Endpoint { get; }
    protected abstract string ModelSettingKey { get; }
    protected abstract string ApiKeySettingKey { get; }
    protected abstract string RequestTemplateSettingKey { get; }
    protected virtual bool StrictJsonSchema => false;

    public override string? ModelName => _model;

    private async Task InitializeAsync(string sourceLanguage, string targetLanguage)
    {
        if (_initialized)
        {
            return;
        }

        try
        {
            await _initLock.WaitAsync();
            if (_initialized)
            {
                return;
            }

            Dictionary<string, string> settings = await _settings.GetSettings([
                ModelSettingKey,
                RequestTemplateSettingKey,
                SettingKeys.Translation.AiPrompt,
                SettingKeys.Translation.AiUserPrompt,
                SettingKeys.Translation.ProofreadPrompt,
                SettingKeys.Translation.ProofreadUserPrompt,
                SettingKeys.Translation.RequestTimeout,
                SettingKeys.Translation.MaxRetries,
                SettingKeys.Translation.RetryDelay,
                SettingKeys.Translation.RetryDelayMultiplier,
                SettingKeys.Translation.LanguageCodeFormat
            ]);

            _model = settings[ModelSettingKey];
            _apiKey = await _settings.GetEncryptedSetting(ApiKeySettingKey);
            _requestTemplate = !string.IsNullOrEmpty(settings[RequestTemplateSettingKey])
                ? settings[RequestTemplateSettingKey]
                : _requestTemplateService.GetDefaultTemplate(RequestTemplateSettingKey);

            if (string.IsNullOrEmpty(_model) || string.IsNullOrEmpty(_apiKey))
            {
                throw new InvalidOperationException($"{ProviderName} API key or model is not configured.");
            }

            SetLanguageReplacements(sourceLanguage, targetLanguage, settings[SettingKeys.Translation.LanguageCodeFormat]);
            _prompt = settings[SettingKeys.Translation.AiPrompt];
            _userPrompt = settings[SettingKeys.Translation.AiUserPrompt];
            _proofreadPrompt = settings.GetValueOrDefault(SettingKeys.Translation.ProofreadPrompt);
            _proofreadUserPrompt = settings.GetValueOrDefault(SettingKeys.Translation.ProofreadUserPrompt);

            int requestTimeout = int.TryParse(settings[SettingKeys.Translation.RequestTimeout], out int timeOut)
                ? timeOut
                : 5;
            _httpClient.Timeout = TimeSpan.FromMinutes(requestTimeout);

            _maxRetries = int.TryParse(settings[SettingKeys.Translation.MaxRetries], out int maxRetries)
                ? maxRetries
                : 5;
            int retryDelaySeconds = int.TryParse(settings[SettingKeys.Translation.RetryDelay], out int delaySeconds)
                ? delaySeconds
                : 1;
            _retryDelay = TimeSpan.FromSeconds(retryDelaySeconds);
            _retryDelayMultiplier = int.TryParse(settings[SettingKeys.Translation.RetryDelayMultiplier], out int multiplier)
                ? multiplier
                : 2;

            _initialized = true;
        }
        finally
        {
            _initLock.Release();
        }
    }

    public override async Task<string> TranslateAsync(
        string text,
        string sourceLanguage,
        string targetLanguage,
        List<string>? contextLinesBefore,
        List<string>? contextLinesAfter,
        CancellationToken cancellationToken)
    {
        await InitializeAsync(sourceLanguage, targetLanguage);

        using CancellationTokenSource retry = new();
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, retry.Token);

        TimeSpan delay = _retryDelay;
        for (int attempt = 1; attempt <= _maxRetries; attempt++)
        {
            try
            {
                Dictionary<string, string> replacements = GetReplacements(_model!, text, contextLinesBefore, contextLinesAfter);
                return await CompleteWithApi(replacements, linked.Token);
            }
            catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
            {
                if (attempt == _maxRetries)
                {
                    _logger.LogError(ex, "Max retries exhausted ({StatusCode}) for text: {Text}", ex.StatusCode, text);
                    throw new TranslationException($"Retry limit reached after {ex.StatusCode}.", ex);
                }

                TimeSpan wait = ex.GetRetryDelay(delay);
                _logger.LogWarning(
                    "{ServiceName} received {StatusCode}. Retrying in {Delay}... (Attempt {Attempt}/{MaxRetries})",
                    ProviderName, ex.StatusCode, wait, attempt, _maxRetries);

                await Task.Delay(wait, linked.Token).ConfigureAwait(false);
                delay = TimeSpan.FromTicks(delay.Ticks * _retryDelayMultiplier);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred during {ServiceName} translation", ProviderName);
                throw new TranslationException($"Failed to translate using {ProviderName}", ex);
            }
        }

        throw new TranslationException("Translation failed after maximum retry attempts.");
    }

    public async Task<string> ProofreadAsync(
        string sourceText,
        string translatedText,
        string sourceLanguage,
        string targetLanguage,
        CancellationToken cancellationToken)
    {
        await InitializeAsync(sourceLanguage, targetLanguage);

        using CancellationTokenSource retry = new();
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, retry.Token);

        TimeSpan delay = _retryDelay;
        for (int attempt = 1; attempt <= _maxRetries; attempt++)
        {
            try
            {
                Dictionary<string, string> replacements = GetProofreadReplacements(_model!, sourceText, translatedText);
                return await CompleteWithApi(replacements, linked.Token);
            }
            catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
            {
                if (attempt == _maxRetries)
                {
                    _logger.LogError(ex, "Max retries exhausted ({StatusCode}) for text: {Text}", ex.StatusCode, translatedText);
                    throw new TranslationException($"Retry limit reached after {ex.StatusCode}.", ex);
                }

                TimeSpan wait = ex.GetRetryDelay(delay);
                _logger.LogWarning(
                    "{ServiceName} received {StatusCode}. Retrying in {Delay}... (Attempt {Attempt}/{MaxRetries})",
                    ProviderName, ex.StatusCode, wait, attempt, _maxRetries);

                await Task.Delay(wait, linked.Token).ConfigureAwait(false);
                delay = TimeSpan.FromTicks(delay.Ticks * _retryDelayMultiplier);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred during {ServiceName} proofread", ProviderName);
                throw new TranslationException($"Failed to proofread using {ProviderName}", ex);
            }
        }

        throw new TranslationException("Proofread failed after maximum retry attempts.");
    }

    public async Task<Dictionary<int, string>> TranslateBatchAsync(
        List<BatchSubtitleItem> subtitleBatch,
        string sourceLanguage,
        string targetLanguage,
        CancellationToken cancellationToken)
    {
        await InitializeAsync(sourceLanguage, targetLanguage);

        using CancellationTokenSource retry = new();
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, retry.Token);

        TimeSpan delay = _retryDelay;
        for (int attempt = 1; attempt <= _maxRetries; attempt++)
        {
            try
            {
                return ValidateAllPositions(subtitleBatch, await TranslateBatchWithApi(subtitleBatch, linked.Token));
            }
            catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
            {
                if (attempt == _maxRetries)
                {
                    _logger.LogError(ex, "Max retries exhausted ({StatusCode}) for batch translation", ex.StatusCode);
                    throw new TranslationException($"Retry limit reached after {ex.StatusCode}.", ex);
                }

                TimeSpan wait = ex.GetRetryDelay(delay);
                _logger.LogWarning(
                    "{ServiceName} received {StatusCode}. Retrying in {Delay}... (Attempt {Attempt}/{MaxRetries})",
                    ProviderName, ex.StatusCode, wait, attempt, _maxRetries);

                await Task.Delay(wait, linked.Token).ConfigureAwait(false);
                delay = TimeSpan.FromTicks(delay.Ticks * _retryDelayMultiplier);
            }
            catch (TranslationParseException ex)
            {
                if (attempt == _maxRetries)
                {
                    _logger.LogError(ex, "Max retries exhausted for batch translation, the model kept returning an unparsable response");
                    throw new TranslationException("Retry limit reached after unparsable response.", ex);
                }

                _logger.LogWarning(
                    "{ServiceName} returned an unparsable response. Retrying in {Delay}... (Attempt {Attempt}/{MaxRetries})",
                    ProviderName, delay, attempt, _maxRetries);

                await Task.Delay(delay, linked.Token).ConfigureAwait(false);
                delay = TimeSpan.FromTicks(delay.Ticks * _retryDelayMultiplier);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error during batch translation attempt {Attempt}", attempt);
                throw new TranslationException("Unexpected error occurred during batch translation.", ex);
            }
        }

        throw new TranslationException("Batch translation failed after maximum retry attempts.");
    }

    private static HttpRequestMessage CreateRequest(HttpMethod method, string url, string apiKey, string? bodyJson = null)
    {
        HttpRequestMessage request = new(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (bodyJson != null)
        {
            request.Content = new StringContent(bodyJson, Encoding.UTF8, "application/json");
        }

        return request;
    }

    private async Task<string> CompleteWithApi(
        Dictionary<string, string> replacements,
        CancellationToken cancellationToken)
    {
        string requestUrl = $"{Endpoint}/chat/completions";
        string bodyJson = _requestTemplateService.BuildRequestBody(_requestTemplate!, replacements);
        using HttpRequestMessage request = CreateRequest(HttpMethod.Post, requestUrl, _apiKey!, bodyJson);
        HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
            {
                throw new HttpRequestException(
                    $"{ProviderName} returned {response.StatusCode}", null, response.StatusCode).WithRetryAfter(response);
            }

            string responseContent = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogError(
                "{ServiceName} API request failed with status {StatusCode}: {ResponseContent}",
                ProviderName, response.StatusCode, responseContent);
            throw new TranslationException(
                $"{ProviderName} API request failed with status {response.StatusCode}: {responseContent}");
        }

        ChatCompletionResponse? completionResponse =
            await response.Content.ReadFromJsonAsync<ChatCompletionResponse>(cancellationToken);
        if (completionResponse?.Choices == null || completionResponse.Choices.Count == 0)
        {
            throw new TranslationException($"No completion choices returned from {ProviderName}");
        }

        return completionResponse.Choices[0].Message.Content;
    }

    private async Task<Dictionary<int, string>> TranslateBatchWithApi(
        List<BatchSubtitleItem> subtitleBatch,
        CancellationToken cancellationToken)
    {
        string requestUrl = $"{Endpoint}/chat/completions";
        object schema = new
        {
            type = "object",
            properties = new
            {
                translations = new
                {
                    type = "array",
                    items = new
                    {
                        type = "object",
                        properties = new
                        {
                            position = new
                            {
                                type = "integer"
                            },
                            line = new
                            {
                                type = "string",
                                description = $"Subtitle text translated into {_replacements["targetLanguage"]}"
                            }
                        },
                        required = new[] { "position", "line" },
                        additionalProperties = false
                    }
                }
            },
            required = new[] { "translations" },
            additionalProperties = false
        };

        object jsonSchema = StrictJsonSchema
            ? new { name = "batch_translation_response", strict = true, schema }
            : new { name = "batch_translation_response", schema };

        object responseFormat = new
        {
            type = "json_schema",
            json_schema = jsonSchema
        };

        Dictionary<string, string> replacements = GetBatchReplacements(_model!, JsonSerializer.Serialize(subtitleBatch));
        string bodyJson = _requestTemplateService.BuildRequestBody(_requestTemplate!, replacements);
        bodyJson = _requestTemplateService.SetRequestFields(bodyJson, new Dictionary<string, object?>
        {
            ["response_format"] = responseFormat
        });

        using HttpRequestMessage request = CreateRequest(HttpMethod.Post, requestUrl, _apiKey!, bodyJson);
        HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
            {
                throw new HttpRequestException(
                    $"Batch translation using {ProviderName} API failed with {response.StatusCode}.",
                    null, response.StatusCode).WithRetryAfter(response);
            }

            string responseContent = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogError(
                "{ServiceName} batch API request failed with status {StatusCode}: {ResponseContent}",
                ProviderName, response.StatusCode, responseContent);
            throw new TranslationException(
                $"{ProviderName} batch API request failed with status {response.StatusCode}: {responseContent}");
        }

        ChatCompletionResponse? completionResponse = await response.Content.ReadFromJsonAsync<ChatCompletionResponse>(cancellationToken);
        if (completionResponse?.Choices == null || completionResponse.Choices.Count == 0)
        {
            throw new TranslationException($"No completion choices returned from {ProviderName}");
        }

        string translatedJson = completionResponse.Choices[0].Message.Content;
        try
        {
            JsonElement responseWrapper = JsonSerializer.Deserialize<JsonElement>(translatedJson);
            if (!responseWrapper.TryGetProperty("translations", out JsonElement translationsElement))
            {
                throw new TranslationParseException("Response does not contain 'translations' property");
            }

            List<StructuredBatchResponse>? translatedItems =
                JsonSerializer.Deserialize<List<StructuredBatchResponse>>(translationsElement.GetRawText(), StructuredBatchSerializerOptions);
            if (translatedItems == null)
            {
                throw new TranslationParseException("Failed to deserialize translated subtitles");
            }

            return MergeByPosition(translatedItems);
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "Failed to parse translated JSON: {Json}", translatedJson);
            throw new TranslationParseException("Failed to parse translated subtitles", ex);
        }
    }

    public override async Task<ModelsResponse> GetModels()
    {
        string? apiKey = await _settings.GetEncryptedSetting(ApiKeySettingKey);

        if (string.IsNullOrEmpty(apiKey))
        {
            return new ModelsResponse
            {
                Message = $"{ProviderName} API key is not configured."
            };
        }

        try
        {
            string requestUrl = $"{Endpoint}/models";
            using HttpRequestMessage request = CreateRequest(HttpMethod.Get, requestUrl, apiKey);
            HttpResponseMessage response = await _httpClient.SendAsync(request);

            if (!response.IsSuccessStatusCode)
            {
                string responseContent = await response.Content.ReadAsStringAsync();
                _logger.LogError(
                    "Failed to fetch models. Status: {StatusCode}, response: {ResponseContent}",
                    response.StatusCode, responseContent);
                return new ModelsResponse
                {
                    Message = $"Failed to fetch models. Status: {response.StatusCode}, response: {responseContent}"
                };
            }

            ModelsListResponse? modelsResponse = await response.Content.ReadFromJsonAsync<ModelsListResponse>();

            if (modelsResponse?.Data == null)
            {
                return new ModelsResponse
                {
                    Message = $"No models data returned from {ProviderName} API."
                };
            }

            List<LabelValue> labelValues = modelsResponse.Data
                .Select(model => new LabelValue
                {
                    Label = model.Id,
                    Value = model.Id
                })
                .ToList();

            return new ModelsResponse
            {
                Options = labelValues
            };
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "HTTP error fetching models from {ServiceName} API", ProviderName);
            return new ModelsResponse
            {
                Message = $"HTTP error fetching models from {ProviderName} API: {ex.Message}"
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching models from {ServiceName} API", ProviderName);
            return new ModelsResponse
            {
                Message = $"Error fetching models from {ProviderName} API: {ex.Message}"
            };
        }
    }
}
