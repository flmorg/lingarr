using Lingarr.Core.Enum;

namespace Lingarr.Server.Models.Api;

public class MissingSubtitleItem
{
    public int MediaId { get; set; }
    public MediaType MediaType { get; set; }
    public required string Title { get; set; }
    public required string SourceLanguage { get; set; }
    public List<string> MissingLanguages { get; set; } = new();
}
