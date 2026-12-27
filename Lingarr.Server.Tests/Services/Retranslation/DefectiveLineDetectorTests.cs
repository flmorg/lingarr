using Lingarr.Server.Services.Retranslation;
using Xunit;

namespace Lingarr.Server.Tests.Services.Retranslation;

public class DefectiveLineDetectorTests
{
    [Theory]
    [InlineData("I will be right back.", "I will be right back.")]
    [InlineData("I will be right back.", "")]
    [InlineData("{\\an8}SEND", "{\\an8TRIMITE")]
    [InlineData("But what about him?", "Dar, dar, dar, dar, dar, dar.")]
    [InlineData("Yes.", "Da, sigur că da, o să vin imediat ce termin treaba.")]
    public void IsDefective_BrokenLine_ReturnsTrue(string source, string target)
    {
        Assert.True(DefectiveLineDetector.IsDefective(source, target));
    }

    [Theory]
    [InlineData("I will be right back.", "Mă întorc imediat.")]
    [InlineData("{\\an8}<i>SEND</i>", "{\\an8}<i>TRIMITE</i>")]
    [InlineData("<i>Wen Yifan.</i>", "<i>Wen Yifan.</i>")]
    [InlineData("- Dian. - Xiang Lang?", "- Dian.\n- Xiang Lang?")]
    [InlineData("Woof, woof, woof, woof.", "Ham, ham, ham, ham.")]
    [InlineData("...", "...")]
    public void IsDefective_GoodLine_ReturnsFalse(string source, string target)
    {
        Assert.False(DefectiveLineDetector.IsDefective(source, target));
    }
}
