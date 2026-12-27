using System.Text;
using System.Text.RegularExpressions;
using WeCantSpell.Hunspell;

namespace Lingarr.Server.Services.Proofread;

public partial class SpellChecker
{
    private const string Vowels = "aăâeiîou";
    private const string Letters = "abcdefghijklmnopqrstuvwxyzăâîșț";
    private const string SentenceEnd = ".?!…-\n[♪:";
    private const int MaxCandidates = 10;
    private const int MaxEditCandidates = 8;
    private const int MaxSuggestions = 5;
    private const int MaxTransliterations = 64;

    private static readonly string[] StructureTokens = ["[", "]", "{", "}", "<i>", "</i>", "♪", "\n"];

    private static readonly Dictionary<char, string> DiacriticVariants = new()
    {
        ['a'] = "ăâ", ['ă'] = "aâ", ['â'] = "aă", ['i'] = "î", ['î'] = "i",
        ['s'] = "ș", ['ș'] = "s", ['t'] = "ț", ['ț'] = "t"
    };

    private static readonly Dictionary<char, string> Transliterations = new()
    {
        ['а'] = "a", ['е'] = "e", ['о'] = "o", ['р'] = "pr", ['с'] = "cs", ['х'] = "x", ['у'] = "yu",
        ['к'] = "k", ['м'] = "m", ['т'] = "t", ['н'] = "nh", ['и'] = "i", ['в'] = "vb"
    };

    private readonly WordList _wordList;
    private readonly HashSet<string> _allowedWords;
    private readonly HashSet<string> _commonWords;

    public SpellChecker(WordList wordList, IEnumerable<string> allowedWords, IEnumerable<string>? commonWords = null)
    {
        _wordList = wordList;
        _commonWords = (commonWords ?? []).Select(word => FoldCedilla(word.ToLowerInvariant())).ToHashSet();
        _allowedWords = allowedWords.Select(word => word.ToLowerInvariant()).ToHashSet();
    }

    public static SpellChecker Load(string directory, string languageCode, string allowedWords)
    {
        string prefix = languageCode.Replace('-', '_');
        string? dictionaryFile = Directory.Exists(directory)
            ? Directory.GetFiles(directory, "*.dic")
                .Where(file => File.Exists(Path.ChangeExtension(file, ".aff")))
                .Where(file =>
                {
                    string name = Path.GetFileNameWithoutExtension(file);
                    return name.Equals(prefix, StringComparison.OrdinalIgnoreCase)
                           || name.StartsWith(prefix + "_", StringComparison.OrdinalIgnoreCase);
                })
                .OrderBy(file => file, StringComparer.Ordinal)
                .FirstOrDefault()
            : null;
        if (dictionaryFile == null)
        {
            throw new FileNotFoundException(
                $"No Hunspell dictionary for '{languageCode}' found in '{directory}'. Add {prefix}.dic and {prefix}.aff.");
        }

        WordList wordList = WordList.CreateFromFiles(dictionaryFile, Path.ChangeExtension(dictionaryFile, ".aff"));
        string[] words = allowedWords.Split([',', ' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries);
        string frequencyFile = Path.ChangeExtension(dictionaryFile, ".txt");
        IEnumerable<string> commonWords = File.Exists(frequencyFile)
            ? File.ReadLines(frequencyFile).Select(line => line.Split(' ')[0]).Where(word => word.Length > 0)
            : [];
        return new SpellChecker(wordList, words, commonWords);
    }

    public List<string> FlagLine(string text, string source)
    {
        string clean = TagPattern().Replace(text, " ");
        HashSet<string> sourceWords = Words(source).Select(word => word.ToLowerInvariant()).ToHashSet();
        List<string> rejected = [];
        foreach (Match match in WordPattern().Matches(clean))
        {
            string word = match.Value;
            string lower = word.ToLowerInvariant();
            if (IsNonLatin(word))
            {
                rejected.Add(word);
                continue;
            }

            if (IsLoanword(lower) || lower.Split('-', StringSplitOptions.RemoveEmptyEntries).All(IsLoanword))
            {
                continue;
            }

            if (char.IsUpper(word[0]) && (sourceWords.Contains(lower) || !IsSentenceStart(clean, match.Index)))
            {
                continue;
            }

            if (!IsKnown(word) && !IsCommon(lower, sourceWords))
            {
                rejected.Add(word);
            }
        }

        return rejected;
    }

    public bool IsUntranslated(string text, string source)
    {
        List<string> words = Words(TagPattern().Replace(text, " "));
        if (words.Count == 0)
        {
            return false;
        }

        HashSet<string> sourceWords = Words(source).Select(word => word.ToLowerInvariant()).ToHashSet();
        int same = words.Count(word => sourceWords.Contains(word.ToLowerInvariant()) && !IsKnown(word));
        return same * 2 > words.Count;
    }

    public List<string> Candidates(string word)
    {
        string lower = word.ToLowerInvariant();
        HashSet<string> found = [];

        void Keep(string candidate)
        {
            if (candidate != lower && _wordList.Check(candidate))
            {
                found.Add(candidate);
            }
        }

        if (IsNonLatin(lower))
        {
            IEnumerable<string> options = lower.Select(letter =>
                IsNonLatin(letter.ToString()) && Transliterations.TryGetValue(letter, out string? latin)
                    ? latin
                    : letter.ToString());
            foreach (string combination in Combine(options).Take(MaxTransliterations))
            {
                Keep(combination);
            }

            return found.OrderBy(candidate => candidate, StringComparer.Ordinal).Take(MaxEditCandidates).ToList();
        }

        List<int> vowelPositions = Positions(lower, letter => Vowels.Contains(letter));
        foreach (int[] positions in Choose(vowelPositions))
        {
            foreach (string replacement in Combine(positions.Select(_ => Vowels)))
            {
                Keep(Replace(lower, positions, replacement));
            }
        }

        foreach (string variant in WithOtherDiacritics(lower))
        {
            Keep(variant);
        }

        for (int index = 0; index <= lower.Length; index++)
        {
            foreach (char letter in Letters)
            {
                Keep(lower.Insert(index, letter.ToString()));
                if (index < lower.Length)
                {
                    Keep(lower[..index] + letter + lower[(index + 1)..]);
                }
            }

            if (index < lower.Length)
            {
                Keep(lower.Remove(index, 1));
            }
        }

        List<string> ranked = found
            .OrderBy(candidate => Distance(Fold(candidate), Fold(lower)))
            .ThenBy(candidate => Distance(candidate, lower))
            .ThenBy(candidate => candidate, StringComparer.Ordinal)
            .Take(MaxEditCandidates)
            .ToList();
        foreach (string suggestion in _wordList.Suggest(word).Take(MaxSuggestions))
        {
            if (!suggestion.Contains(' ') && !suggestion.Contains('-')
                && suggestion.Any(char.IsLetter) && suggestion == suggestion.ToLowerInvariant()
                && !ranked.Contains(suggestion))
            {
                ranked.Add(suggestion);
            }
        }

        return ranked.Take(MaxCandidates).ToList();
    }

    public static bool IsNonLatin(string text)
    {
        return text.EnumerateRunes().Any(rune => Rune.IsLetter(rune) && !IsLatin(rune.Value));
    }

    public static bool SameStructure(string first, string second)
    {
        return StructureTokens.All(token => Count(first, token) == Count(second, token));
    }

    private bool IsKnown(string word)
    {
        word = FoldCedilla(word);
        if (Lookup(word) || IsLoanword(word.ToLowerInvariant()))
        {
            return true;
        }

        string[] parts = word.Split('-', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2
            || !parts.All(part => Lookup(part) || part.Length <= 2 || _allowedWords.Contains(part.ToLowerInvariant())))
        {
            return false;
        }

        return parts.Count(part => part.Length > 3) <= 1;
    }

    private bool IsCommon(string lower, HashSet<string> sourceWords)
    {
        string word = FoldCedilla(lower);
        return _commonWords.Contains(word)
               && !sourceWords.Contains(lower)
               && !WithOtherDiacritics(word).Any(_wordList.Check);
    }

    private static IEnumerable<string> WithOtherDiacritics(string lower)
    {
        List<int> diacriticPositions = Positions(lower, letter => DiacriticVariants.ContainsKey(letter));
        foreach (int[] positions in Choose(diacriticPositions))
        {
            foreach (string replacement in Combine(positions.Select(position => DiacriticVariants[lower[position]])))
            {
                yield return Replace(lower, positions, replacement);
            }
        }
    }

    private static string FoldCedilla(string word)
    {
        return word.Replace('ş', 'ș').Replace('ţ', 'ț').Replace('Ş', 'Ș').Replace('Ţ', 'Ț');
    }

    private bool Lookup(string word)
    {
        return _wordList.Check(word) || _wordList.Check(word.ToLowerInvariant());
    }

    private bool IsLoanword(string lower)
    {
        if (_allowedWords.Contains(lower))
        {
            return true;
        }

        Match match = LoanSuffixPattern().Match(lower);
        return match.Success && _allowedWords.Contains(match.Groups[1].Value);
    }

    private static bool IsSentenceStart(string text, int index)
    {
        string before = text[..index].TrimEnd(' ', '"', '\'', '„', '«', '(');
        return before.Length == 0 || SentenceEnd.Contains(before[^1]);
    }

    private static bool IsLatin(int codePoint)
    {
        return codePoint <= 0x024F
               || codePoint is >= 0x1E00 and <= 0x1EFF
               || codePoint is >= 0x2C60 and <= 0x2C7F
               || codePoint is >= 0xA720 and <= 0xA7FF
               || codePoint is >= 0xAB30 and <= 0xAB6F
               || codePoint is >= 0xFF21 and <= 0xFF3A
               || codePoint is >= 0xFF41 and <= 0xFF5A;
    }

    private static List<string> Words(string text)
    {
        return WordPattern().Matches(text).Select(match => match.Value).ToList();
    }

    private static List<int> Positions(string word, Func<char, bool> predicate)
    {
        return Enumerable.Range(0, word.Length).Where(index => predicate(word[index])).ToList();
    }

    private static IEnumerable<int[]> Choose(List<int> positions)
    {
        for (int first = 0; first < positions.Count; first++)
        {
            yield return [positions[first]];
        }

        for (int first = 0; first < positions.Count; first++)
        {
            for (int second = first + 1; second < positions.Count; second++)
            {
                yield return [positions[first], positions[second]];
            }
        }
    }

    private static IEnumerable<string> Combine(IEnumerable<string> options)
    {
        IEnumerable<string> combinations = [string.Empty];
        foreach (string option in options)
        {
            string current = option;
            combinations = combinations.SelectMany(prefix => current.Select(letter => prefix + letter));
        }

        return combinations;
    }

    private static string Replace(string word, int[] positions, string replacement)
    {
        char[] letters = word.ToCharArray();
        for (int index = 0; index < positions.Length; index++)
        {
            letters[positions[index]] = replacement[index];
        }

        return new string(letters);
    }

    private static int Distance(string candidate, string word)
    {
        return candidate.Zip(word).Count(pair => pair.First != pair.Second) + Math.Abs(candidate.Length - word.Length);
    }

    private static string Fold(string word)
    {
        return string.Concat(word.Select(letter => letter switch
        {
            'ă' or 'â' => 'a',
            'î' => 'i',
            'ș' => 's',
            'ț' => 't',
            _ => letter
        }));
    }

    private static int Count(string text, string token)
    {
        int count = 0;
        int index = text.IndexOf(token, StringComparison.Ordinal);
        while (index >= 0)
        {
            count++;
            index = text.IndexOf(token, index + token.Length, StringComparison.Ordinal);
        }

        return count;
    }

    [GeneratedRegex(@"[^\W\d_]+(?:-[^\W\d_]+)*")]
    private static partial Regex WordPattern();

    [GeneratedRegex("</?[a-zA-Z][^>]*>")]
    private static partial Regex TagPattern();

    [GeneratedRegex("^(.+?)-?(ul|ului|urile|uri|urilor|ele|elor|ii|ilor|a|ei)$")]
    private static partial Regex LoanSuffixPattern();
}
