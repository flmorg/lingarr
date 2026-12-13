using Lingarr.Server.Models.Api;

namespace Lingarr.Server.Interfaces.Services;

public interface IMissingSubtitleService
{
    Task<MissingSubtitleResult> GetMissing(int pageNumber, int pageSize, bool rescan);
}
