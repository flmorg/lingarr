using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using Lingarr.Contracts.Models;
using Lingarr.Contracts.Translation;
using Lingarr.Core.Configuration;
using Lingarr.Core.Entities;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Interfaces.Services.Translation;
using Lingarr.Server.Models;
using Lingarr.Server.Services.Translation;
using Moq;

namespace Lingarr.Server.Tests.Services.Translation;

public class TranslationServiceTesterTests
{
    private readonly Mock<ITranslationServiceInstanceService> _instances = new();
    private readonly Mock<ITranslationServiceFactory> _factory = new();
    private readonly Mock<ISettingService> _settings = new();
    private readonly Mock<ITranslationService> _service = new();
    private readonly TranslationServiceInstance _instance = new() { Id = 3, Provider = "openai", Name = "OpenAI" };

    private TranslationServiceTester CreateTester()
    {
        _instances.Setup(instances => instances.GetInstance(3)).ReturnsAsync(_instance);
        _settings.Setup(settings => settings.GetSettingAsJson<SourceLanguage>(SettingKeys.Translation.SourceLanguages))
            .ReturnsAsync([new SourceLanguage { Name = "English", Code = "en" }]);
        _settings.Setup(settings => settings.GetSettingAsJson<TargetLanguage>(SettingKeys.Translation.TargetLanguages))
            .ReturnsAsync([new TargetLanguage { Name = "Dutch", Code = "nl" }]);
        _factory.Setup(factory => factory.CreateTranslationService(_instance)).Returns(_service.Object);
        return new TranslationServiceTester(_instances.Object, _factory.Object, _settings.Object);
    }

    [Fact]
    public async Task Test_WithUnknownInstance_ReturnsNull()
    {
        TranslationServiceTester tester = CreateTester();

        Assert.Null(await tester.Test(99, CancellationToken.None));
    }

    [Fact]
    public async Task Test_WhenTranslationSucceeds_ReturnsTranslatedText()
    {
        TranslationServiceTester tester = CreateTester();
        _service.Setup(service => service.TranslateAsync(
                "Hello, how are you?", "en", "nl", null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync("Hallo, hoe gaat het?");

        var result = await tester.Test(3, CancellationToken.None);

        Assert.NotNull(result);
        Assert.True(result.Success);
        Assert.Equal("Hallo, hoe gaat het?", result.TranslatedText);
    }

    [Fact]
    public async Task Test_WhenTranslationThrows_ReturnsError()
    {
        TranslationServiceTester tester = CreateTester();
        _service.Setup(service => service.TranslateAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), null, null, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("boom"));

        var result = await tester.Test(3, CancellationToken.None);

        Assert.NotNull(result);
        Assert.False(result.Success);
        Assert.Equal("boom", result.Error);
    }
}
