using Lingarr.Server.Attributes;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Models.Api;
using Microsoft.AspNetCore.Mvc;

namespace Lingarr.Server.Controllers;

[ApiController]
[LingarrAuthorize]
[Route("api/media")]
public class MediaInsightsController : ControllerBase
{
    private const int MaxPageSize = 200;

    private readonly IShowCoverageService _showCoverageService;
    private readonly IMissingSubtitleService _missingSubtitleService;

    public MediaInsightsController(
        IShowCoverageService showCoverageService,
        IMissingSubtitleService missingSubtitleService)
    {
        _showCoverageService = showCoverageService;
        _missingSubtitleService = missingSubtitleService;
    }

    [HttpGet("shows/coverage")]
    public async Task<ActionResult<List<ShowCoverage>>> GetCoverage([FromQuery] List<int> ids)
    {
        return Ok(await _showCoverageService.GetCoverage(ids));
    }

    [HttpGet("missing")]
    public async Task<ActionResult<MissingSubtitleResult>> GetMissing(
        int pageNumber = 1,
        int pageSize = 50,
        bool rescan = false)
    {
        int safePageNumber = Math.Max(1, pageNumber);
        int safePageSize = Math.Clamp(pageSize, 1, MaxPageSize);
        return Ok(await _missingSubtitleService.GetMissing(safePageNumber, safePageSize, rescan));
    }
}
