namespace Lingarr.Server.Models.Api;

public sealed class DashboardServiceState
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required string Provider { get; init; }
    public bool? Reachable { get; init; }
    public string? Model { get; init; }
    public bool? ModelListed { get; init; }
    public bool? ModelLoaded { get; init; }
    public string? Error { get; init; }
}
