using Lingarr.Server.Models.Api;

namespace Lingarr.Server.Interfaces.Services;

public interface IShowCoverageService
{
    Task<List<ShowCoverage>> GetCoverage(IReadOnlyCollection<int> showIds);
}
