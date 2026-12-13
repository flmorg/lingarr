namespace Lingarr.Server.Models.Api;

public class MissingSubtitleResult
{
    public IEnumerable<MissingSubtitleItem> Items { get; set; } = Enumerable.Empty<MissingSubtitleItem>();
    public required int TotalCount { get; set; }
    public required int PageNumber { get; set; }
    public required int PageSize { get; set; }
    public bool Truncated { get; set; }
    public DateTimeOffset ScannedAt { get; set; }
}
