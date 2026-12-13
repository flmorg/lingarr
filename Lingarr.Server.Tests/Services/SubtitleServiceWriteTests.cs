using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Lingarr.Server.Models.FileSystem;
using Lingarr.Server.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Lingarr.Server.Tests.Services;

public class SubtitleServiceWriteTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
    private readonly SubtitleService _subtitleService = new(
        NullLogger<SubtitleService>.Instance,
        new LanguageCodeService());

    public SubtitleServiceWriteTests()
    {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        Directory.Delete(_directory, true);
    }

    private static List<SubtitleItem> Subtitles() =>
    [
        new SubtitleItem
        {
            Position = 1,
            StartTime = 1000,
            EndTime = 2500,
            Lines = ["Hello"],
            PlaintextLines = ["Hello"],
            TranslatedLines = ["Bună ziua"]
        }
    ];

    [Theory]
    [InlineData("Episode.ro.srt")]
    [InlineData("Episode.ro.ass")]
    public async Task WriteSubtitles_ShouldWriteFileAndRemoveTempFile(string fileName)
    {
        string path = Path.Combine(_directory, fileName);

        await _subtitleService.WriteSubtitles(path, Subtitles(), false);

        Assert.True(File.Exists(path));
        Assert.Contains("Bună ziua", await File.ReadAllTextAsync(path));
        Assert.False(File.Exists(Path.Combine(_directory, $".{fileName}.tmp")));
    }

    [Fact]
    public async Task WriteSubtitles_ShouldReplaceExistingFile()
    {
        string path = Path.Combine(_directory, "Episode.ro.srt");
        await File.WriteAllTextAsync(path, "old");

        await _subtitleService.WriteSubtitles(path, Subtitles(), false);

        string content = await File.ReadAllTextAsync(path);
        Assert.DoesNotContain("old", content);
        Assert.Contains("00:00:01,000 --> 00:00:02,500", content);
    }
}
