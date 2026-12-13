using System.Diagnostics;
using Lingarr.Contracts.Models;
using Lingarr.Core.Configuration;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Interfaces.Services.Translation;
using Lingarr.Server.Models;
using Lingarr.Server.Models.Api;

namespace Lingarr.Server.Services.Translation;

public class TranslationServiceTester : ITranslationServiceTester
{
    private const string SampleText = "Hello, how are you?";

    private readonly ITranslationServiceInstanceService _instanceService;
    private readonly ITranslationServiceFactory _factory;
    private readonly ISettingService _settingService;

    public TranslationServiceTester(
        ITranslationServiceInstanceService instanceService,
        ITranslationServiceFactory factory,
        ISettingService settingService)
    {
        _instanceService = instanceService;
        _factory = factory;
        _settingService = settingService;
    }

    /// <inheritdoc />
    public async Task<TranslationServiceTestResponse?> Test(int id, CancellationToken cancellationToken)
    {
        var instance = await _instanceService.GetInstance(id);
        if (instance is null)
        {
            return null;
        }

        Stopwatch stopwatch = Stopwatch.StartNew();
        try
        {
            List<SourceLanguage> sourceLanguages =
                await _settingService.GetSettingAsJson<SourceLanguage>(SettingKeys.Translation.SourceLanguages);
            List<TargetLanguage> targetLanguages =
                await _settingService.GetSettingAsJson<TargetLanguage>(SettingKeys.Translation.TargetLanguages);
            string? sourceLanguage = sourceLanguages.FirstOrDefault()?.Code;
            string? targetLanguage = targetLanguages.FirstOrDefault()?.Code;
            if (sourceLanguage is null || targetLanguage is null)
            {
                return Failure(stopwatch, "Select at least one source and one target language first.");
            }

            var service = _factory.CreateTranslationService(instance);
            string translated = await service.TranslateAsync(
                SampleText,
                sourceLanguage,
                targetLanguage,
                null,
                null,
                cancellationToken);
            return new TranslationServiceTestResponse
            {
                Success = true,
                TranslatedText = translated,
                LatencyMs = stopwatch.ElapsedMilliseconds
            };
        }
        catch (Exception exception)
        {
            return Failure(stopwatch, exception.Message);
        }
    }

    private static TranslationServiceTestResponse Failure(Stopwatch stopwatch, string error)
    {
        return new TranslationServiceTestResponse
        {
            Success = false,
            LatencyMs = stopwatch.ElapsedMilliseconds,
            Error = error
        };
    }
}
