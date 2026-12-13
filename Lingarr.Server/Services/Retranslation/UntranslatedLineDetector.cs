using System.Text.RegularExpressions;

namespace Lingarr.Server.Services.Retranslation;

public static partial class UntranslatedLineDetector
{
    private const int MaxNameWords = 3;

    public static bool IsUntranslated(string source, string target)
    {
        string cleanSource = Clean(source);
        if (!cleanSource.Any(char.IsLetter))
        {
            return false;
        }

        if (cleanSource.ToUpperInvariant() == cleanSource && cleanSource.Split(' ').Length <= MaxNameWords)
        {
            return false;
        }

        return string.Equals(cleanSource, Clean(target), StringComparison.OrdinalIgnoreCase);
    }

    private static string Clean(string text)
    {
        string withoutMarkup = MarkupPattern().Replace(text, " ");
        return WhitespacePattern().Replace(withoutMarkup, " ").Trim();
    }

    [GeneratedRegex(@"<[^>]+>|\{[^}]*\}")]
    private static partial Regex MarkupPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespacePattern();
}
