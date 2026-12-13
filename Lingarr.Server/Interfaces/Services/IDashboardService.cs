using Lingarr.Server.Models.Api;

namespace Lingarr.Server.Interfaces.Services;

public interface IDashboardService
{
    /// <summary>
    /// Builds the dashboard overview with the active queue, the latest failed requests and the state of every
    /// configured translation service.
    /// </summary>
    Task<DashboardOverviewResponse> GetOverview(CancellationToken cancellationToken);
}
