using System.Text.RegularExpressions;

namespace Lingarr.Server.Services.Retranslation;

public static partial class DefectiveLineDetector
{
    private const double MaxLengthRatio = 2.5;
    private const int LengthMargin = 15;

    public static bool IsDefective(string source, string target)
    {
        string cleanSource = Clean(source);
        string cleanTarget = Clean(target);
        if (!cleanSource.Any(char.IsLetter))
        {
            return false;
        }

        return cleanTarget.Length == 0
               || (UntranslatedLineDetector.IsUntranslated(source, target) && !NamesPattern().IsMatch(cleanSource))
               || (cleanTarget.IndexOfAny(['{', '}']) >= 0 && cleanSource.IndexOfAny(['{', '}']) < 0)
               || (LoopPattern().IsMatch(cleanTarget) && !RepeatPattern().IsMatch(cleanSource))
               || cleanTarget.Length > cleanSource.Length * MaxLengthRatio + LengthMargin;
    }

    private static string Clean(string text)
    {
        return WhitespacePattern().Replace(MarkupPattern().Replace(text, " "), " ").Trim();
    }

    [GeneratedRegex(@"<[^>]+>|\{\\[^{}]*\}")]
    private static partial Regex MarkupPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespacePattern();

    [GeneratedRegex(@"^(?:\W*\p{Lu}[\p{L}'’-]*){2,}\W*$")]
    private static partial Regex NamesPattern();

    [GeneratedRegex(@"\b(\w+)(?:\W+\1\b){3,}", RegexOptions.IgnoreCase)]
    private static partial Regex LoopPattern();

    [GeneratedRegex(@"\b(\w+)(?:\W+\1\b)+", RegexOptions.IgnoreCase)]
    private static partial Regex RepeatPattern();
}
