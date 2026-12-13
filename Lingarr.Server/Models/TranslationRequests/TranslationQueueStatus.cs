namespace Lingarr.Server.Models.TranslationRequests;

public class TranslationQueueStatus
{
    public int PendingCount { get; set; }
    public int InProgressCount { get; set; }
    public double? LinesPerMinute { get; set; }
    public int? EstimatedSecondsRemaining { get; set; }
    public bool Paused { get; set; }
}
