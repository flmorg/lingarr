namespace Lingarr.Server.Models.Api;

/// <summary>
/// Represents the outcome of a test translation with one translation service instance.
/// </summary>
public sealed class TranslationServiceTestResponse
{
    public required bool Success { get; init; }
    public string? TranslatedText { get; init; }
    public required long LatencyMs { get; init; }
    public string? Error { get; init; }
}
