using Lingarr.Server.Models.TranslationRequests;

namespace Lingarr.Server.Services;

public static class TranslationQueueEstimator
{
    public static double? GetLinesPerMinute(IReadOnlyCollection<TranslationRun> recentRuns)
    {
        double totalMinutes = recentRuns.Sum(run => run.Duration.TotalMinutes);
        if (totalMinutes <= 0)
        {
            return null;
        }

        return recentRuns.Sum(run => run.Lines) / totalMinutes;
    }

    public static int? GetEstimatedSecondsRemaining(
        IReadOnlyCollection<int?> pendingTotalLines,
        int inProgressRemainingLines,
        IReadOnlyCollection<TranslationRun> recentRuns)
    {
        double? linesPerMinute = GetLinesPerMinute(recentRuns);
        if (linesPerMinute is null or <= 0)
        {
            return null;
        }

        double averageLines = recentRuns.Count > 0 ? recentRuns.Average(run => run.Lines) : 0;
        double pendingLines = pendingTotalLines.Sum(totalLines => totalLines ?? averageLines);
        double totalLines = pendingLines + inProgressRemainingLines;

        return (int)Math.Round(totalLines / linesPerMinute.Value * 60);
    }
}
