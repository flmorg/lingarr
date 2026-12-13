namespace Lingarr.Server.Models;

public record TranslationOptions
{
    public bool UseBatchTranslation { get; init; }
    public int MaxBatchSize { get; init; }
    public bool StripSubtitleFormatting { get; init; }
    public bool PreserveLineBreaks { get; init; }
    public int AiContextBefore { get; init; }
    public int AiContextAfter { get; init; }
    public bool AiContextUseTranslated { get; init; }
    public bool FixOverlappingSubtitles { get; init; }
    public bool AddTranslatorInfo { get; init; }
    public bool RemoveLanguageTag { get; init; }
    public bool UseSubtitleTagging { get; init; }
    public string SubtitleTag { get; init; } = string.Empty;
    public string SubtitleOutputPattern { get; init; } = string.Empty;
    public bool AutoHealUntranslatedLines { get; init; }
    public bool ProofreadAfterTranslation { get; init; }
    public bool ValidateSubtitles { get; init; }
    public SubtitleValidationOptions Validation { get; init; } = new();
}
