namespace Lingarr.Server.Models.Api;

public sealed class DashboardOverviewResponse
{
    public required IReadOnlyList<DashboardActiveRequest> InProgress { get; init; }
    public required int PendingCount { get; init; }
    public required IReadOnlyList<DashboardFailure> RecentFailures { get; init; }
    public required IReadOnlyList<DashboardServiceState> Services { get; init; }
}
