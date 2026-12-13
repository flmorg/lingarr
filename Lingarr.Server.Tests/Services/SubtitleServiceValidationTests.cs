using System;
using System.IO;
using Lingarr.Server.Models;
using Lingarr.Server.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Lingarr.Server.Tests.Services;

public class SubtitleServiceValidationTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
    private readonly SubtitleService _subtitleService = new(
        NullLogger<SubtitleService>.Instance,
        new LanguageCodeService());

    public SubtitleServiceValidationTests()
    {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        Directory.Delete(_directory, true);
    }

    private static SubtitleValidationOptions Options() => new()
    {
        MaxFileSizeBytes = 1024 * 1024,
        MaxSubtitleLength = 500,
        MinSubtitleLength = 2,
        MinDurationMs = 500,
        MaxDurationSecs = 10
    };

    private string WriteSrt(string content)
    {
        string path = Path.Combine(_directory, "test.srt");
        File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public void ValidateSubtitle_WithOverlappingCues_IsValid()
    {
        string path = WriteSrt(
            "1\n00:00:01,000 --> 00:00:04,000\nFirst line\n\n" +
            "2\n00:00:03,000 --> 00:00:06,000\nSecond line\n");

        SubtitleValidationResult result = _subtitleService.ValidateSubtitle(path, Options());

        Assert.True(result.IsValid);
        Assert.Null(result.Reason);
    }

    [Fact]
    public void ValidateSubtitle_WithShortCue_ReturnsReason()
    {
        string path = WriteSrt(
            "1\n00:00:01,000 --> 00:00:04,000\nFirst line\n\n" +
            "2\n00:00:05,000 --> 00:00:05,473\nSecond line\n");

        SubtitleValidationResult result = _subtitleService.ValidateSubtitle(path, Options());

        Assert.False(result.IsValid);
        Assert.Equal("cue 2 lasts 473 ms, minimum is 500 ms", result.Reason);
    }
}
