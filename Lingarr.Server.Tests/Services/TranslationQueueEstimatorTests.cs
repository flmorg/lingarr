using System;
using Lingarr.Server.Models.TranslationRequests;
using Lingarr.Server.Services;
using Xunit;

namespace Lingarr.Server.Tests.Services;

public class TranslationQueueEstimatorTests
{
    private static readonly TranslationRun[] Runs =
    [
        new TranslationRun(600, TimeSpan.FromMinutes(10)),
        new TranslationRun(1400, TimeSpan.FromMinutes(10))
    ];

    [Fact]
    public void GetLinesPerMinute_WithoutRuns_ReturnsNull()
    {
        Assert.Null(TranslationQueueEstimator.GetLinesPerMinute([]));
    }

    [Fact]
    public void GetLinesPerMinute_UsesTotalLinesOverTotalTime()
    {
        Assert.Equal(100, TranslationQueueEstimator.GetLinesPerMinute(Runs));
    }

    [Fact]
    public void GetEstimatedSecondsRemaining_UsesAverageLinesForUnknownTotals()
    {
        int? seconds = TranslationQueueEstimator.GetEstimatedSecondsRemaining([500, null], 0, Runs);

        Assert.Equal(900, seconds);
    }

    [Fact]
    public void GetEstimatedSecondsRemaining_AddsInProgressRemainingLines()
    {
        int? seconds = TranslationQueueEstimator.GetEstimatedSecondsRemaining([], 100, Runs);

        Assert.Equal(60, seconds);
    }

    [Fact]
    public void GetEstimatedSecondsRemaining_WithoutRuns_ReturnsNull()
    {
        Assert.Null(TranslationQueueEstimator.GetEstimatedSecondsRemaining([500], 0, []));
    }
}
