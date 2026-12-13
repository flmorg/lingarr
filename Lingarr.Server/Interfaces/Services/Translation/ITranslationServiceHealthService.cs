using Lingarr.Server.Models.Api;

namespace Lingarr.Server.Interfaces.Services.Translation;

public interface ITranslationServiceHealthService
{
    /// <summary>
    /// Checks every configured translation service instance. Results are cached for 30 seconds, each check times
    /// out after 3 seconds and failures are reported in the result instead of being thrown.
    /// </summary>
    Task<IReadOnlyList<DashboardServiceState>> GetStates(CancellationToken cancellationToken);
}
