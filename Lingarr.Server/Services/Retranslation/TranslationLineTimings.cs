using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Models;
using Lingarr.Server.Models.FileSystem;

namespace Lingarr.Server.Services.Retranslation;

public static class TranslationLineTimings
{
    public static async Task Apply(
        ISubtitleService subtitleService,
        string? sourcePath,
        List<TranslationRequestSubtitleLines> lines,
        ILogger logger)
    {
        if (lines.Count == 0 || string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath))
        {
            return;
        }

        try
        {
            List<SubtitleItem> subtitles = await subtitleService.ReadSubtitles(sourcePath);
            Dictionary<int, SubtitleItem> byPosition = subtitles
                .GroupBy(subtitle => subtitle.Position)
                .ToDictionary(group => group.Key, group => group.First());
            foreach (TranslationRequestSubtitleLines line in lines)
            {
                if (byPosition.TryGetValue(line.Position, out SubtitleItem? subtitle))
                {
                    line.StartTime = subtitle.StartTime;
                    line.EndTime = subtitle.EndTime;
                }
            }
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not read cue timings from {Path}", sourcePath);
        }
    }
}
