namespace Lingarr.Server.Models;

public class TranslationRequestSubtitleLines
{
    public int Position { get; set; }
    public required string Source { get; set; }
    public required string Target { get; set; }
    public string? Service { get; set; }
    public bool ProofreadChanged { get; set; }
    public string? PreviousTarget { get; set; }
    public int? StartTime { get; set; }
    public int? EndTime { get; set; }
}
