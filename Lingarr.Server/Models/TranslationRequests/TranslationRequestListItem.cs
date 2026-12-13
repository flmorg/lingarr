using Lingarr.Core.Enum;

namespace Lingarr.Server.Models.TranslationRequests;

public class TranslationRequestListItem
{
    public int Id { get; set; }
    public string? JobId { get; set; }
    public int? MediaId { get; set; }
    public required string Title { get; set; }
    public required string SourceLanguage { get; set; }
    public required string TargetLanguage { get; set; }
    public string? SubtitleToTranslate { get; set; }
    public string? TranslatedSubtitle { get; set; }
    public required MediaType MediaType { get; set; }
    public required TranslationStatus Status { get; set; }
    public TranslationJobType? JobType { get; set; }
    public int Progress { get; set; }
    public int? ProcessedLines { get; set; }
    public int? TotalLines { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public string? ErrorMessage { get; set; }
    public int? ProofreadChangedLines { get; set; }
    public int? ProofreadCheckedLines { get; set; }
    public bool IsPriority { get; set; }
    public int? QueuePosition { get; set; }
}
