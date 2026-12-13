using Lingarr.Server.Services.Translation;
using Xunit;

namespace Lingarr.Server.Tests.Services.Translation;

public class TranslationServiceHealthServiceTests
{
    [Theory]
    [InlineData("http://host:8080/v1/chat/completions", "http://host:8080/v1/models")]
    [InlineData("http://host:8080/proxy/v1", "http://host:8080/proxy/v1/models")]
    [InlineData("http://host:11434/api/generate", "http://host:11434/v1/models")]
    [InlineData("https://host", "https://host/v1/models")]
    public void ResolveModelsUrl_WithEndpoint_ReturnsModelsUrl(string endpoint, string expected)
    {
        Assert.Equal(expected, TranslationServiceHealthService.ResolveModelsUrl(endpoint));
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("not a url")]
    [InlineData("ftp://host/v1")]
    public void ResolveModelsUrl_WithInvalidEndpoint_ReturnsNull(string? endpoint)
    {
        Assert.Null(TranslationServiceHealthService.ResolveModelsUrl(endpoint));
    }

    [Fact]
    public void ParseModelStatus_WithLoadedFlag_ReportsListedAndLoaded()
    {
        string json = """{"data":[{"id":"a","loaded":false},{"id":"B","loaded":true}]}""";

        Assert.Equal((true, true), TranslationServiceHealthService.ParseModelStatus(json, "b"));
        Assert.Equal((true, false), TranslationServiceHealthService.ParseModelStatus(json, "a"));
    }

    [Fact]
    public void ParseModelStatus_WithoutLoadedFlag_ReportsListedOnly()
    {
        string json = """{"data":[{"id":"a"}]}""";

        Assert.Equal((true, null), TranslationServiceHealthService.ParseModelStatus(json, "a"));
        Assert.Equal((false, null), TranslationServiceHealthService.ParseModelStatus(json, "missing"));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"other":1}""")]
    public void ParseModelStatus_WithoutModelList_ReportsUnknown(string json)
    {
        Assert.Equal((null, null), TranslationServiceHealthService.ParseModelStatus(json, "a"));
    }
}
