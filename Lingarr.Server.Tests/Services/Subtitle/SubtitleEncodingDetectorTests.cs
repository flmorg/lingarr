using System.Text;
using Lingarr.Server.Services.Subtitle;
using Xunit;

namespace Lingarr.Server.Tests.Services.Subtitle;

public class SubtitleEncodingDetectorTests
{
    private const string Text = "Caș éè ü";

    [Fact]
    public void Detect_Utf8Bom_ReturnsUtf8()
    {
        byte[] bytes = [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(Text)];

        Assert.Equal(Encoding.UTF8.CodePage, SubtitleEncodingDetector.Detect(bytes).CodePage);
    }

    [Fact]
    public void Detect_PlainUtf8WithDiacritics_ReturnsUtf8()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(Text);

        Assert.Equal(Encoding.UTF8.CodePage, SubtitleEncodingDetector.Detect(bytes).CodePage);
    }

    [Fact]
    public void Detect_Utf16LeBom_ReturnsUnicode()
    {
        byte[] bytes = [0xFF, 0xFE, .. Encoding.Unicode.GetBytes(Text)];

        Assert.Equal(Encoding.Unicode.CodePage, SubtitleEncodingDetector.Detect(bytes).CodePage);
    }

    [Fact]
    public void Detect_Cp1252Bytes_ReturnsWindows1252()
    {
        byte[] bytes = [0x63, 0xE9, 0x20, 0xFC];

        Encoding encoding = SubtitleEncodingDetector.Detect(bytes);

        Assert.Equal(1252, encoding.CodePage);
        Assert.Equal("cé ü", encoding.GetString(bytes));
    }
}
