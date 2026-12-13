using Lingarr.Server.Services.Retranslation;
using Xunit;

namespace Lingarr.Server.Tests.Services.Retranslation;

public class UntranslatedLineDetectorTests
{
    [Theory]
    [InlineData("I will be right back.", "I will be right back.")]
    [InlineData("I will be right back.", "  i will be   RIGHT back. ")]
    [InlineData("<i>Where are you going?</i>", "Where are you going?")]
    public void IsUntranslated_SameText_ReturnsTrue(string source, string target)
    {
        Assert.True(UntranslatedLineDetector.IsUntranslated(source, target));
    }

    [Theory]
    [InlineData("I will be right back.", "Ik ben zo terug.")]
    [InlineData("12", "12")]
    [InlineData("...", "...")]
    [InlineData("♪ ♪", "♪ ♪")]
    [InlineData("JOHN", "JOHN")]
    [InlineData("MARY JANE", "MARY JANE")]
    public void IsUntranslated_DifferentOrIgnoredText_ReturnsFalse(string source, string target)
    {
        Assert.False(UntranslatedLineDetector.IsUntranslated(source, target));
    }

    [Fact]
    public void IsUntranslated_LongAllCapsSentence_ReturnsTrue()
    {
        Assert.True(UntranslatedLineDetector.IsUntranslated("GET OUT OF MY HOUSE NOW", "GET OUT OF MY HOUSE NOW"));
    }
}
