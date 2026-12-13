namespace Lingarr.Server.Models;

public class SubtitleValidationResult
{
    public bool IsValid { get; init; }
    public string? Reason { get; init; }

    public static SubtitleValidationResult Valid() => new() { IsValid = true };

    public static SubtitleValidationResult Invalid(string reason) => new() { IsValid = false, Reason = reason };
}
