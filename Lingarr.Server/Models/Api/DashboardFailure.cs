namespace Lingarr.Server.Models.Api;

public sealed class DashboardFailure
{
    public required int Id { get; init; }
    public required string Title { get; init; }
    public required DateTimeOffset FailedAt { get; init; }
    public string? Error { get; init; }
}
