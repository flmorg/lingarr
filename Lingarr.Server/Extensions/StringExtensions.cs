using System.Text;
using System.Text.RegularExpressions;

namespace Lingarr.Server.Extensions;

public static class StringExtensions
{
    /// <summary>
    /// Splits text into lines based on maximum line length, ensuring words are not broken.
    /// </summary>
    /// <param name="text">The text to split into lines.</param>
    /// <param name="maxLineLength">Maximum allowed length per line.</param>
    /// <returns>A list of lines that fit within the specified length.</returns>
    public static List<string> SplitIntoLines(this string text, int maxLineLength)
    {
        var lines = new List<string>();
        var line = new StringBuilder();
        foreach (var word in text.Split(' '))
        {
            if (line.Length == 0)
            {
                line.Append(word);
            }
            else if (line.Length + 1 + word.Length <= maxLineLength)
            {
                line.Append(' ').Append(word);
            }
            else
            {
                lines.Add(line.ToString());
                line.Clear();
                line.Append(word);
            }
        }
        lines.Add(line.ToString());
        return lines;
    }

    public static List<string> SplitIntoBalancedLines(this string text, int lineCount, int maxLineLength)
    {
        if (text.StartsWith('-'))
        {
            string[] speakers = Regex.Split(text, @"\s+(?=-\s*\S)");
            if (speakers.Length == lineCount)
            {
                return speakers.ToList();
            }
        }

        List<string> lines = [];
        string remaining = text;
        for (int left = lineCount; left > 1 && remaining.Length > maxLineLength; left--)
        {
            int target = remaining.Length / left;
            int before = remaining.LastIndexOf(' ', target);
            int after = remaining.IndexOf(' ', target);
            if (before <= 0 && after < 0)
            {
                break;
            }

            int split = before <= 0 || (after >= 0 && after - target < target - before) ? after : before;
            lines.Add(remaining[..split]);
            remaining = remaining[(split + 1)..];
        }

        lines.Add(remaining);
        return lines;
    }
}
