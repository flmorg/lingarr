using Lingarr.Core.Enum;

namespace Lingarr.Server.Models;

public class TranslationRequestEventsResponse
{
    public required TranslationStatus Status { get; set; }
    public int Progress { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public string? ErrorMessage { get; set; }
    public int? ProcessedLines { get; set; }
    public int? TotalLines { get; set; }
    public TranslationJobType? JobType { get; set; }
    public List<TranslationRequestEventDetail> Events { get; set; } = [];
}
