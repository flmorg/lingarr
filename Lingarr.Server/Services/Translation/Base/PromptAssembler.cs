using System.Text.RegularExpressions;

using Lingarr.Server.Models;

namespace Lingarr.Server.Services.Translation.Base;

public static class PromptAssembler
{
    public const string GlossaryKey = "glossary";
    private const string GlossaryPlaceholder = "{glossary}";
    private const string GlossaryHeader = "Use these fixed translations:";
    private static readonly Regex PlaceholderPattern = new(@"\{(\w+)\}", RegexOptions.Compiled);

    public static string ReplacePlaceholders(string? template, Dictionary<string, string> replacements)
    {
        if (string.IsNullOrEmpty(template))
        {
            return string.Empty;
        }

        return PlaceholderPattern.Replace(template, match =>
            replacements.TryGetValue(match.Groups[1].Value, out string? value) ? value : match.Value);
    }

    public static string NormalizeGlossary(string? glossary)
    {
        if (string.IsNullOrWhiteSpace(glossary))
        {
            return string.Empty;
        }

        IEnumerable<string> entries = glossary
            .Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.Length > 0);
        return string.Join("\n", entries);
    }

    public static string BuildSystemPrompt(
        string? prompt,
        MediaPromptContext? context,
        Dictionary<string, string> replacements)
    {
        string template = !string.IsNullOrWhiteSpace(context?.PromptOverride)
            ? context.PromptOverride
            : prompt ?? string.Empty;
        string glossary = NormalizeGlossary(context?.Glossary);
        if (glossary.Length > 0 && !template.Contains(GlossaryPlaceholder))
        {
            template = $"{template}\n\n{GlossaryHeader}\n{GlossaryPlaceholder}";
        }

        Dictionary<string, string> withGlossary = new(replacements)
        {
            [GlossaryKey] = glossary
        };
        return ReplacePlaceholders(template, withGlossary);
    }
}
