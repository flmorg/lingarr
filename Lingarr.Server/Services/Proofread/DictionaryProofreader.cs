using System.Text.Encodings.Web;
using System.Text.Json;
using Lingarr.Contracts.Translation;
using Lingarr.Server.Models;

namespace Lingarr.Server.Services.Proofread;

public class DictionaryProofreader
{
    private const int FixRounds = 3;
    private const int RetranslateAttempts = 2;
    private const int PreviousLines = 2;

    private const string FixPrompt =
        "You fix {targetLanguage} subtitle lines. A {targetLanguage} spell checker rejected some words. " +
        "Each rejected word has a list of real {targetLanguage} candidate words. For each rejected word, " +
        "choose the candidate that fits the sentence, the speaker and the grammar. If no candidate fits, " +
        "rewrite that part with other real {targetLanguage} words. Change nothing else in the line. " +
        "Keep brackets, <i> tags, line breaks, names and honorifics. Return the full fixed line for every position.";

    private const string ForceNote = " The rejected words are wrong and must not appear in your answer.";

    private const string RetranslatePrompt =
        "Translate each {sourceLanguage} subtitle line to natural spoken {targetLanguage} with correct diacritics. " +
        "Use the previous {targetLanguage} lines for context, speaker and gender. Do not use any word listed as forbidden. " +
        "Translate sound cues inside brackets and keep the brackets. Keep <i> tags, line breaks, names and honorifics. " +
        "Return the line for every position.";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly SpellChecker _spellChecker;
    private readonly IStructuredCompletionService _completionService;

    public DictionaryProofreader(SpellChecker spellChecker, IStructuredCompletionService completionService)
    {
        _spellChecker = spellChecker;
        _completionService = completionService;
    }

    public async Task<DictionaryProofreadResult> Proofread(
        List<string> translated,
        List<string> source,
        string sourceLanguage,
        string targetLanguage,
        CancellationToken cancellationToken,
        Func<int, Task>? reportProgress = null)
    {
        int step = 0;
        async Task Report()
        {
            step++;
            if (reportProgress != null)
            {
                await reportProgress(step * 100 / (FixRounds + RetranslateAttempts));
            }
        }

        Dictionary<int, List<string>> flagged = Flag(translated, source, Enumerable.Range(0, translated.Count));
        int flaggedCount = flagged.Count;
        HashSet<int> toRetranslate = flagged
            .Where(entry => _spellChecker.IsUntranslated(translated[entry.Key], source[entry.Key])
                            || entry.Value.Any(word =>
                                SpellChecker.IsNonLatin(word) && _spellChecker.Candidates(word).Count == 0))
            .Select(entry => entry.Key)
            .ToHashSet();

        for (int round = 0; round < FixRounds; round++)
        {
            List<int> pending = flagged.Keys.Where(index => !toRetranslate.Contains(index)).ToList();
            if (pending.Count == 0)
            {
                break;
            }

            var items = pending.Select(index => new
            {
                position = index + 1,
                source = source[index],
                previous_lines = Previous(translated, index),
                line = translated[index],
                rejected = flagged[index].Distinct().ToDictionary(word => word, _spellChecker.Candidates)
            });
            Dictionary<int, string> result = await _completionService.CompleteLinesAsync(
                round == 0 ? FixPrompt : FixPrompt + ForceNote,
                JsonSerializer.Serialize(items, SerializerOptions),
                sourceLanguage,
                targetLanguage,
                cancellationToken);
            await Report();

            foreach (int index in pending)
            {
                if (result.TryGetValue(index + 1, out string? line)
                    && !string.IsNullOrWhiteSpace(line)
                    && SpellChecker.SameStructure(line, translated[index]))
                {
                    translated[index] = line;
                }
            }

            flagged = Flag(translated, source, flagged.Keys);
        }

        for (int attempt = 0; attempt < RetranslateAttempts && flagged.Count > 0; attempt++)
        {
            var items = flagged.Select(entry => new
            {
                position = entry.Key + 1,
                source = source[entry.Key],
                previous_lines = Previous(translated, entry.Key),
                forbidden = entry.Value.Distinct().ToList()
            });
            Dictionary<int, string> result = await _completionService.CompleteLinesAsync(
                RetranslatePrompt,
                JsonSerializer.Serialize(items, SerializerOptions),
                sourceLanguage,
                targetLanguage,
                cancellationToken);
            await Report();

            foreach (int index in flagged.Keys.ToList())
            {
                if (result.TryGetValue(index + 1, out string? line)
                    && !string.IsNullOrWhiteSpace(line)
                    && SpellChecker.SameStructure(line, source[index])
                    && _spellChecker.FlagLine(line, source[index]).Count == 0)
                {
                    translated[index] = line;
                    flagged.Remove(index);
                }
            }
        }

        return new DictionaryProofreadResult
        {
            Flagged = flaggedCount,
            Remaining = flagged
        };
    }

    private Dictionary<int, List<string>> Flag(List<string> translated, List<string> source, IEnumerable<int> indexes)
    {
        return indexes
            .Select(index => (index, words: _spellChecker.FlagLine(translated[index], source[index])))
            .Where(entry => entry.words.Count > 0)
            .ToDictionary(entry => entry.index, entry => entry.words);
    }

    private static List<string> Previous(List<string> translated, int index)
    {
        int start = Math.Max(0, index - PreviousLines);
        return translated.GetRange(start, index - start);
    }
}
