using System.Text.RegularExpressions;

namespace Lingarr.Server.Services.Subtitle;

public sealed class SubtitleLineMarkup
{
    private static readonly Regex LinePattern = new(
        @"^(?<override>(?:\{\\[^{}]*\})*)(?<dash>-\s*)?(?<open>(?:<[^/<>][^<>]*>)*)(?<body>.*?)(?<close>(?:</[^<>]+>)*)$",
        RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex DashPattern = new(@"^-\s*", RegexOptions.Compiled);

    public required string Text { get; init; }
    private string Override { get; init; } = string.Empty;
    private string Open { get; init; } = string.Empty;
    private string Close { get; init; } = string.Empty;

    public static SubtitleLineMarkup Parse(string line)
    {
        Match match = LinePattern.Match(line.Trim());
        string dash = match.Groups["dash"].Value;
        string open = match.Groups["open"].Value;
        string body = match.Groups["body"].Value;
        string close = match.Groups["close"].Value;
        bool wrapsWholeLine = open.Count(character => character == '<') == close.Count(character => character == '<')
                              && !body.Contains('<');

        return new SubtitleLineMarkup
        {
            Override = match.Groups["override"].Value,
            Open = wrapsWholeLine ? open : string.Empty,
            Close = wrapsWholeLine ? close : string.Empty,
            Text = wrapsWholeLine ? dash + body : dash + open + body + close
        };
    }

    public static List<string> Restore(IReadOnlyList<SubtitleLineMarkup> source, IReadOnlyList<string> translated)
    {
        if (source.Count == translated.Count)
        {
            return translated.Select((line, index) => source[index].Wrap(line)).ToList();
        }

        SubtitleLineMarkup first = source[0];
        bool sameTags = source.All(line => line.Open == first.Open);
        return translated
            .Select((line, index) => new SubtitleLineMarkup
            {
                Text = line,
                Override = index == 0 ? first.Override : string.Empty,
                Open = sameTags ? first.Open : string.Empty,
                Close = sameTags ? first.Close : string.Empty
            }.Wrap(line))
            .ToList();
    }

    private string Wrap(string translated)
    {
        string dash = Open.Length > 0 ? DashPattern.Match(translated).Value : string.Empty;
        return Override + dash + Open + translated[dash.Length..] + Close;
    }
}
