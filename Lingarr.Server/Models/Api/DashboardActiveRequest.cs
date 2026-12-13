namespace Lingarr.Server.Models.Api;

public sealed class DashboardActiveRequest
{
    public required int Id { get; init; }
    public required string Title { get; init; }
    public required int Progress { get; init; }
    public int? ProcessedLines { get; init; }
    public int? TotalLines { get; init; }
}
