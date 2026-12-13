using System.IO;
using Lingarr.Server.Services;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace Lingarr.Server.Tests.Services;

public class SubtitleServiceCreateFilePathTests
{
    private readonly SubtitleService _service = new(
        new Mock<ILogger<SubtitleService>>().Object,
        new LanguageCodeService());

    private static string Combine(string name) => Path.Combine("media", name);

    [Fact]
    public void CreateFilePath_EmptyPattern_KeepsLegacyName()
    {
        string result = _service.CreateFilePath("media/Episode.en.srt", "ro", "");

        Assert.Equal(Combine("Episode.ro.srt"), result);
    }

    [Fact]
    public void CreateFilePath_EmptyPatternWithCaptionAndTag_KeepsLegacyOrder()
    {
        string result = _service.CreateFilePath("media/Episode.en.hi.srt", "ro", "ai");

        Assert.Equal(Combine("Episode.ro.hi.ai.srt"), result);
    }

    [Fact]
    public void CreateFilePath_DefaultPatternWithoutLanguage_HasNoDoubleDots()
    {
        string result = _service.CreateFilePath("media/Episode.en.srt", "", "", "{name}.{lang}.{tag}");

        Assert.Equal(Combine("Episode.srt"), result);
    }

    [Fact]
    public void CreateFilePath_CustomPattern_AppliesTokens()
    {
        string result = _service.CreateFilePath("media/Episode.en.srt", "ro", "ai", "{name}.{tag}.{lang}");

        Assert.Equal(Combine("Episode.ai.ro.srt"), result);
    }

    [Fact]
    public void CreateFilePath_EmptyTagInCustomPattern_CollapsesSeparator()
    {
        string result = _service.CreateFilePath("media/Episode.en.srt", "ro", "", "{name}.{tag}.{lang}");

        Assert.Equal(Combine("Episode.ro.srt"), result);
    }

    [Fact]
    public void CreateFilePath_PatternWithoutNameToken_FallsBackToDefault()
    {
        string result = _service.CreateFilePath("media/Episode.en.srt", "ro", "", "{lang}");

        Assert.Equal(Combine("Episode.ro.srt"), result);
    }
}
