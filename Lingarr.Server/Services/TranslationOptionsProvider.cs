using Lingarr.Core.Configuration;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Models;

namespace Lingarr.Server.Services;

public class TranslationOptionsProvider : ITranslationOptionsProvider
{
    private const int DefaultMaxBatchSize = 10000;
    private const long DefaultMaxFileSizeBytes = 2 * 1024 * 1024;
    private const int DefaultMaxSubtitleLength = 500;
    private const int DefaultMinSubtitleLength = 2;
    private const double DefaultMinDurationMs = 500;
    private const double DefaultMaxDurationSecs = 10;

    private readonly ISettingService _settingService;

    public TranslationOptionsProvider(ISettingService settingService)
    {
        _settingService = settingService;
    }

    public async Task<TranslationOptions> GetOptions()
    {
        Dictionary<string, string> settings = await _settingService.GetSettings([
            SettingKeys.Translation.UseBatchTranslation,
            SettingKeys.Translation.MaxBatchSize,
            SettingKeys.Translation.StripSubtitleFormatting,
            SettingKeys.Translation.PreserveLineBreaks,
            SettingKeys.Translation.AiContextBefore,
            SettingKeys.Translation.AiContextAfter,
            SettingKeys.Translation.AiContextUseTranslated,
            SettingKeys.Translation.FixOverlappingSubtitles,
            SettingKeys.Translation.AddTranslatorInfo,
            SettingKeys.Translation.RemoveLanguageTag,
            SettingKeys.Translation.UseSubtitleTagging,
            SettingKeys.Translation.SubtitleTag,
            SettingKeys.Translation.SubtitleOutputPattern,
            SettingKeys.Translation.AutoHealUntranslatedLines,
            SettingKeys.Translation.ProofreadAfterTranslation,
            SettingKeys.SubtitleValidation.ValidateSubtitles,
            SettingKeys.SubtitleValidation.MaxFileSizeBytes,
            SettingKeys.SubtitleValidation.MaxSubtitleLength,
            SettingKeys.SubtitleValidation.MinSubtitleLength,
            SettingKeys.SubtitleValidation.MinDurationMs,
            SettingKeys.SubtitleValidation.MaxDurationSecs
        ]);

        bool stripSubtitleFormatting = settings.GetValueOrDefault(SettingKeys.Translation.StripSubtitleFormatting) == "true";

        return new TranslationOptions
        {
            UseBatchTranslation = settings.GetValueOrDefault(SettingKeys.Translation.UseBatchTranslation) == "true",
            MaxBatchSize = int.TryParse(settings.GetValueOrDefault(SettingKeys.Translation.MaxBatchSize), out int maxBatchSize)
                ? maxBatchSize
                : DefaultMaxBatchSize,
            StripSubtitleFormatting = stripSubtitleFormatting,
            PreserveLineBreaks = settings.GetValueOrDefault(SettingKeys.Translation.PreserveLineBreaks) == "true",
            AiContextBefore = int.TryParse(settings.GetValueOrDefault(SettingKeys.Translation.AiContextBefore), out int contextBefore)
                ? contextBefore
                : 0,
            AiContextAfter = int.TryParse(settings.GetValueOrDefault(SettingKeys.Translation.AiContextAfter), out int contextAfter)
                ? contextAfter
                : 0,
            AiContextUseTranslated = settings.GetValueOrDefault(SettingKeys.Translation.AiContextUseTranslated) == "true",
            FixOverlappingSubtitles = settings.GetValueOrDefault(SettingKeys.Translation.FixOverlappingSubtitles) == "true",
            AddTranslatorInfo = settings.GetValueOrDefault(SettingKeys.Translation.AddTranslatorInfo) == "true",
            RemoveLanguageTag = settings.GetValueOrDefault(SettingKeys.Translation.RemoveLanguageTag) != "false",
            UseSubtitleTagging = settings.GetValueOrDefault(SettingKeys.Translation.UseSubtitleTagging) == "true",
            SubtitleTag = settings.GetValueOrDefault(SettingKeys.Translation.SubtitleTag) ?? string.Empty,
            SubtitleOutputPattern = settings.GetValueOrDefault(SettingKeys.Translation.SubtitleOutputPattern) ?? string.Empty,
            AutoHealUntranslatedLines = settings.GetValueOrDefault(SettingKeys.Translation.AutoHealUntranslatedLines) == "true",
            ProofreadAfterTranslation = settings.GetValueOrDefault(SettingKeys.Translation.ProofreadAfterTranslation) == "true",
            ValidateSubtitles = settings.GetValueOrDefault(SettingKeys.SubtitleValidation.ValidateSubtitles) != "false",
            Validation = new SubtitleValidationOptions
            {
                MaxFileSizeBytes = long.TryParse(settings.GetValueOrDefault(SettingKeys.SubtitleValidation.MaxFileSizeBytes), out long maxFileSizeBytes)
                    ? maxFileSizeBytes
                    : DefaultMaxFileSizeBytes,
                MaxSubtitleLength = int.TryParse(settings.GetValueOrDefault(SettingKeys.SubtitleValidation.MaxSubtitleLength), out int maxSubtitleLength)
                    ? maxSubtitleLength
                    : DefaultMaxSubtitleLength,
                MinSubtitleLength = int.TryParse(settings.GetValueOrDefault(SettingKeys.SubtitleValidation.MinSubtitleLength), out int minSubtitleLength)
                    ? minSubtitleLength
                    : DefaultMinSubtitleLength,
                MinDurationMs = double.TryParse(settings.GetValueOrDefault(SettingKeys.SubtitleValidation.MinDurationMs), out double minDurationMs)
                    ? minDurationMs
                    : DefaultMinDurationMs,
                MaxDurationSecs = double.TryParse(settings.GetValueOrDefault(SettingKeys.SubtitleValidation.MaxDurationSecs), out double maxDurationSecs)
                    ? maxDurationSecs
                    : DefaultMaxDurationSecs,
                StripSubtitleFormatting = stripSubtitleFormatting
            }
        };
    }
}
