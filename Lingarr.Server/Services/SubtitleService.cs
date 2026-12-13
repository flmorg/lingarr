using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Lingarr.Contracts.Translation;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Interfaces.Services.Subtitle;
using Lingarr.Server.Models;
using Lingarr.Server.Models.FileSystem;
using Lingarr.Server.Services.Subtitle;
using SubtitleValidationOptions = Lingarr.Server.Models.SubtitleValidationOptions;

namespace Lingarr.Server.Services;

public class SubtitleService : ISubtitleService
{
    internal static readonly string[] SupportedExtensions = [".srt", ".ssa", ".ass"];
    private const string NameToken = "{name}";
    private const string LanguageToken = "{lang}";
    private const string TagToken = "{tag}";
    private const string DefaultOutputPattern = "{name}.{lang}.{tag}";
    private static readonly string[] SupportedCaptions = ["sdh", "cc", "forced", "hi"];

    private readonly ILogger<SubtitleService> _logger;
    private readonly LanguageCodeService _languageCodeService;

    public SubtitleService(
        ILogger<SubtitleService> logger,
        LanguageCodeService languageCodeService)
    {
        _logger = logger;
        _languageCodeService = languageCodeService;
    }

    /// <inheritdoc />
    public Task<List<Subtitles>> GetAllSubtitles(string path)
    {
        if (!Directory.Exists(path))
        {
            _logger.LogInformation(
                "Failed to collect subtitles in path |Red|{Path}|/Red|. Try reindexing or verify that the media is correctly set up in the source system.",
                path);
            return Task.FromResult(new List<Subtitles>());
        }

        var subtitles = new List<Subtitles>();
        foreach (var extension in SupportedExtensions)
        {
            var files = Directory.GetFiles(path, $"*{extension}", SearchOption.AllDirectories);

            var subtitleFiles = files.Select(file =>
            {
                var fileName = Path.GetFileNameWithoutExtension(file);
                var parts = fileName.Split('.').Reverse().ToList();
                var language = "";
                var caption = "";

                // First look for caption
                var captionPart = parts.FirstOrDefault(p => SupportedCaptions.Contains(p.ToLower()));
                if (captionPart != null)
                {
                    caption = captionPart.ToLower();
                    parts.Remove(captionPart);
                }

                // Then look for language in remaining parts
                var languagePart = parts.FirstOrDefault(p => TryGetLanguageByPart(p, out var code));
                if (languagePart != null && TryGetLanguageByPart(languagePart, out var languageCode))
                {
                    language = languageCode;
                    parts.Remove(languagePart);
                }
                // Hindi is an exception, if we didn't find a language, and we did found Hindi, We set that as language
                else if (caption == "hi" && language == "")
                {
                    language = caption;
                    caption = "";
                }

                return new Subtitles
                {
                    Path = file,
                    FileName = fileName,
                    Language = string.IsNullOrEmpty(language) ? "unknown" : language,
                    Caption = caption,
                    Format = extension
                };
            });

            subtitles.AddRange(subtitleFiles);
        }

        return Task.FromResult(subtitles);
    }

    /// <inheritdoc />
    public async Task<List<SubtitleItem>> ReadSubtitles(string filePath)
    {
        var parser = CreateParser(filePath);

        byte[] bytes = await File.ReadAllBytesAsync(filePath);
        using MemoryStream stream = new MemoryStream(bytes);
        return parser.ParseStream(stream, SubtitleEncodingDetector.Detect(bytes));
    }

    /// <inheritdoc />
    public async Task WriteSubtitles(string filePath, List<SubtitleItem> subtitles, bool stripSubtitleFormatting)
    {
        var extension = Path.GetExtension(filePath).ToLower();
        ISubtitleWriter writer = extension switch
        {
            ".srt" => new SrtWriter(),
            ".ssa" or ".ass" => new SsaWriter(),
            _ => throw new NotSupportedException($"Subtitle format {extension} is not supported")
        };

        var directory = Path.GetDirectoryName(filePath);
        if (string.IsNullOrEmpty(directory))
        {
            directory = ".";
        }
        var tempPath = Path.Combine(directory, $".{Path.GetFileName(filePath)}.tmp");

        try
        {
            await using (FileStream fileStream = File.Create(tempPath))
            {
                await writer.WriteStreamAsync(fileStream, subtitles, stripSubtitleFormatting);
                await fileStream.FlushAsync();
                fileStream.Flush(true);
            }

            File.Move(tempPath, filePath, overwrite: true);
        }
        catch
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
            throw;
        }
    }

    /// <inheritdoc />
    public string CreateFilePath(string originalPath, string targetLanguage, string subtitleTag,
        string pattern = "")
    {
        var extension = Path.GetExtension(originalPath);
        var fileNameWithoutExtension = Path.GetFileNameWithoutExtension(originalPath);
        var parts = fileNameWithoutExtension.Split('.');
        var reversedParts = parts.Reverse().ToList();

        // Extract caption if present
        string? caption = null;
        int captionIndex = reversedParts.FindIndex(p => SupportedCaptions.Contains(p.ToLower()));
        if (captionIndex != -1)
        {
            caption = reversedParts[captionIndex].ToLowerInvariant();
            reversedParts.RemoveAt(captionIndex);
        }

        // Extract language
        int languageIndex = reversedParts.FindIndex(part => TryGetLanguageByPart(part, out _));
        if (languageIndex != -1)
        {
            reversedParts.RemoveAt(languageIndex);
        }

        // Resolve target language code
        string? targetLanguageCode = null;
        if (!string.IsNullOrEmpty(targetLanguage)
            && !TryGetLanguageByPart(targetLanguage, out targetLanguageCode))
        {
            targetLanguageCode = targetLanguage;
        }

        string name = string.Join(".", reversedParts.AsEnumerable().Reverse());
        string language = string.Join(".", new[] { targetLanguageCode?.ToLowerInvariant(), caption }
            .Where(part => !string.IsNullOrEmpty(part)));
        string tag = subtitleTag?.ToLowerInvariant() ?? string.Empty;

        string resolvedPattern = !string.IsNullOrWhiteSpace(pattern) && pattern.Contains(NameToken)
            ? pattern
            : DefaultOutputPattern;
        string collapsed = resolvedPattern
            .Replace(LanguageToken, language)
            .Replace(TagToken, tag);
        collapsed = Regex.Replace(collapsed, @"([._\- ])\1+", "$1").Trim('.', '_', '-', ' ');
        string newName = collapsed.Replace(NameToken, name);

        var directory = Path.GetDirectoryName(originalPath) ?? string.Empty;
        return Path.Combine(directory, newName + extension);
    }

    /// <inheritdoc />
    public List<SubtitleItem> FixOverlappingSubtitles(List<SubtitleItem> subtitles)
    {
        const int gap = 20;
        const int minimumDuration = 500;
        var fixCount = 0;

        for (var index = 0; index < subtitles.Count - 1; index++)
        {
            var current = subtitles[index];
            var next = subtitles[index + 1];

            if (current.EndTime + gap <= next.StartTime)
            {
                continue;
            }

            var trimmedEndTime = next.StartTime - gap;
            if (trimmedEndTime - current.StartTime < minimumDuration)
            {
                // Intentionally stacked cues, such as dual-speaker dialogue sharing a
                // timestamp, would become unreadable when trimmed. Keep their timing.
                continue;
            }

            current.EndTime = trimmedEndTime;
            fixCount++;
            _logger.LogDebug("Trimmed subtitle #{Position} to remove overlap with #{NextPosition}",
                current.Position, next.Position);
        }

        _logger.LogInformation("Fixed {FixCount} overlapping subtitles by trimming end times", fixCount);
        return subtitles;
    }

    private static ISubtitleParser CreateParser(string filePath)
    {
        var extension = Path.GetExtension(filePath).ToLower();
        return extension switch
        {
            ".srt" => new SrtParser(),
            ".ssa" or ".ass" => new SsaParser(),
            _ => throw new NotSupportedException($"Subtitle format {extension} is not supported")
        };
    }

    public SubtitleValidationResult ValidateSubtitle(string filePath, SubtitleValidationOptions options)
    {
        if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
        {
            _logger.LogWarning("Cannot validate non-existent subtitle file: {FilePath}", filePath);
            return Invalid("subtitle file does not exist");
        }

        try
        {
<<<<<<< HEAD
            var parser = CreateParser(filePath);
            byte[] bytes = File.ReadAllBytes(filePath);
            using MemoryStream stream = new MemoryStream(bytes);
            return ValidateSubtitleStream(stream, SubtitleEncodingDetector.Detect(bytes), options, parser);
=======
            ISubtitleParser parser = CreateParser(filePath);
            using FileStream stream = File.OpenRead(filePath);
            return ValidateSubtitleStream(stream, Encoding.UTF8, options, parser);
>>>>>>> c0850cf (changed validation to report failure reasons)
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error validating subtitle file: {FilePath}", filePath);
            return Invalid($"subtitle file could not be read: {ex.Message}");
        }
    }

    private SubtitleValidationResult Invalid(string reason)
    {
        _logger.LogWarning("Subtitle validation failed: {Reason}", reason);
        return SubtitleValidationResult.Invalid(reason);
    }

    private SubtitleValidationResult ValidateSubtitleStream(
        Stream subtitleStream,
        Encoding encoding,
        SubtitleValidationOptions options,
        ISubtitleParser parser)
    {
        try
        {
            if (!subtitleStream.CanSeek)
            {
                throw new ArgumentException("Stream must be seekable to validate file size.");
            }

            if (subtitleStream.Length > options.MaxFileSizeBytes)
            {
                return Invalid($"file size {subtitleStream.Length} bytes exceeds maximum of {options.MaxFileSizeBytes} bytes");
            }

            subtitleStream.Seek(0, SeekOrigin.Begin);

            List<SubtitleItem> subtitles = parser.ParseStream(subtitleStream, encoding);

            if (subtitles.Count < 2)
            {
                return Invalid("file contains less than 2 valid cues");
            }

            if (parser is SsaParser)
            {
                return SubtitleValidationResult.Valid();
            }

            int expectedPosition = 1;
            SubtitleItem? previousItem = null;

            foreach (SubtitleItem item in subtitles)
            {
                List<string> contentLines = options.StripSubtitleFormatting ? item.PlaintextLines : item.Lines;

                if (contentLines.Count == 0 || contentLines.All(string.IsNullOrWhiteSpace))
                {
                    return Invalid($"cue {item.Position} has no content");
                }

                string combinedText = string.Join(" ", contentLines);

                string trimmedText = combinedText.Trim();
                if (trimmedText.Length < options.MinSubtitleLength)
                {
                    return Invalid($"cue {item.Position} has {trimmedText.Length} characters, minimum is {options.MinSubtitleLength}");
                }

                if (item.Position != expectedPosition)
                {
                    return Invalid($"cue position mismatch, expected {expectedPosition} but found {item.Position}");
                }

                expectedPosition++;

                if (item.StartTime >= item.EndTime)
                {
                    return Invalid($"cue {item.Position} has invalid timing, start {item.StartTime} ms is not before end {item.EndTime} ms");
                }

                if (combinedText.Length > options.MaxSubtitleLength)
                {
                    return Invalid($"cue {item.Position} has {combinedText.Length} characters, maximum is {options.MaxSubtitleLength}");
                }

                int durationMs = item.EndTime - item.StartTime;
                if (durationMs < options.MinDurationMs)
                {
                    return Invalid($"cue {item.Position} lasts {durationMs} ms, minimum is {options.MinDurationMs} ms");
                }

                if (durationMs > options.MaxDurationSecs * 1000)
                {
                    return Invalid($"cue {item.Position} lasts {durationMs} ms, maximum is {options.MaxDurationSecs * 1000} ms");
                }

                if (previousItem != null && item.StartTime < previousItem.EndTime)
                {
                    return Invalid($"cue {item.Position} overlaps with the previous cue");
                }

                if (contentLines.Any(line => line.Any(c => char.IsControl(c) && c != '\n' && c != '\r')))
                {
                    return Invalid($"cue {item.Position} contains invalid control characters");
                }

                previousItem = item;
            }

            return SubtitleValidationResult.Valid();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Subtitle validation failed");
            return Invalid($"validation error: {ex.Message}");
        }
    }

    /// <summary>
    /// Adds an introductory subtitle at the beginning that identifies the translation service used.
    /// The intro duration is automatically adjusted to avoid overlapping with existing subtitles.
    /// </summary>
    /// <param name="serviceType">The translation service type (e.g., "openai", "google").</param>
    /// <param name="translatedSubtitles">The subtitle list to prepend the intro to.</param>
    /// <param name="translationService">The service instance used to extract model name if available.</param>
    public void AddTranslatorInfo(string serviceType, List<SubtitleItem> translatedSubtitles,
        ITranslationService translationService)
    {
        // Check if the service has a ModelName property
        var serviceName = char.ToUpper(serviceType[0]) + serviceType[1..];

        var modelField = translationService.GetType().GetField("_model",
            BindingFlags.NonPublic | BindingFlags.Instance);

        if (modelField != null)
        {
            var modelName = modelField.GetValue(translationService)?.ToString();
            if (!string.IsNullOrEmpty(modelName))
            {
                serviceName += " - " + modelName;
            }
        }

        var introText = $"# Translated with Lingarr using {serviceName} translator #";
        var introDuration = 5.0; // Default duration in seconds

        // Check if there are existing subtitles and if the first one starts before our intro ends
        if (translatedSubtitles.Count > 0)
        {
            var firstSubtitle = translatedSubtitles[0];
            var firstSubtitleStartTimeSeconds = firstSubtitle.StartTime / 1000.0;

            // If the first subtitle starts before our intro would end, adjust the intro duration
            if (firstSubtitleStartTimeSeconds < introDuration)
            {
                // Leave a small gap (e.g., 0.5 seconds) between intro and first subtitle
                introDuration = Math.Max(0.5, firstSubtitleStartTimeSeconds - 0.5);
                _logger.LogInformation(
                    "Adjusted intro duration to {introDuration} seconds to avoid overlap with first subtitle at {firstStart} seconds",
                    introDuration, firstSubtitleStartTimeSeconds);
            }
        }

        var introSubtitle = new SubtitleItem
        {
            StartTime = 0,
            EndTime = (int)(introDuration * 1000),
            Lines = [introText],
            PlaintextLines = [introText],
            TranslatedLines = [introText],
            // SsaWriter reads items[0].SsaFormat for the header — carry it over.
            SsaFormat = translatedSubtitles.FirstOrDefault()?.SsaFormat
        };

        translatedSubtitles.Insert(0, introSubtitle);
    }

    /// <inheritdoc />
    public async Task<List<Subtitles>> GetSubtitles(string path, string fileName)
    {
        var allSubtitles = await GetAllSubtitles(path);
        return allSubtitles
            .Where(s => s.FileName.StartsWith(fileName + ".") || s.FileName == fileName)
            .ToList();
    }

    /// <inheritdoc />
    public SelectedSourceSubtitle? SelectSourceSubtitle(
        List<Subtitles> matchingSubtitles,
        IReadOnlyList<string> sourceCodes)
    {
        var availableLanguages = matchingSubtitles
            .Select(s => s.Language.ToLowerInvariant())
            .ToHashSet();

        LanguageMatch? bestMatch = null;
        foreach (var sourceCode in sourceCodes)
        {
            bestMatch = _languageCodeService.GetBestMatch(sourceCode, availableLanguages);
            if (bestMatch != null)
            {
                break;
            }
        }

        if (bestMatch == null)
        {
            return null;
        }

        var sourceLanguage = bestMatch.Code;

        var sourceSubtitle = matchingSubtitles
            .Where(s => s.Language.Equals(sourceLanguage, StringComparison.OrdinalIgnoreCase))
            .OrderBy(s => string.IsNullOrEmpty(s.Caption) ? 0 : 1)
            .FirstOrDefault();

        if (sourceSubtitle == null)
        {
            return null;
        }

        return new SelectedSourceSubtitle
        {
            Subtitle = sourceSubtitle,
            SourceLanguage = sourceLanguage,
            AvailableLanguages = availableLanguages
        };
    }

    /// <inheritdoc />
    public bool TargetSubtitleExists(
        List<Subtitles> subtitles,
        string targetLanguage,
        Subtitles sourceSubtitle,
        bool ignoreCaptions)
    {
        return subtitles.Any(subtitle =>
            subtitle.Language.Equals(targetLanguage, StringComparison.OrdinalIgnoreCase)
            && (ignoreCaptions ||
                string.Equals(subtitle.Caption, sourceSubtitle.Caption, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    /// Tries to match the specified <paramref name="part"/> against any known culture/language
    /// and outputs the two-letter ISO language code if found.
    /// </summary>
    /// <param name="part">
    /// The string segment from the file name that may represent a culture or language code.
    /// </param>
    /// <param name="languageCode">
    /// When this method returns, contains the two-letter ISO language code corresponding to the 
    /// matched culture; otherwise, null if no match is found.
    /// </param>
    private bool TryGetLanguageByPart(string part, out string? languageCode)
    {
        languageCode = null;
        if (!_languageCodeService.Validate(part))
        {
            return false;
        }
        
        try
        {
            languageCode = LanguageCodeService.GetNormalizedCode(part);
            return true;
        }
        catch (ArgumentException)
        {
            // Should not happen as we validated
            return false;
        }
    }
}
