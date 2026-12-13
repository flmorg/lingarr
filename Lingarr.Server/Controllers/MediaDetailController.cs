using Lingarr.Core.Data;
using Lingarr.Core.Entities;
using Lingarr.Core.Enum;
using Lingarr.Server.Attributes;
using Lingarr.Server.Models.Api;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Lingarr.Server.Controllers;

[ApiController]
[LingarrAuthorize]
[Route("api/media")]
public class MediaDetailController : ControllerBase
{
    private readonly LingarrDbContext _dbContext;

    public MediaDetailController(LingarrDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    [HttpGet("shows/{id:int}")]
    public async Task<ActionResult<Show>> GetShow(int id)
    {
        Show? show = await _dbContext.Shows
            .Include(s => s.Images)
            .Include(s => s.Seasons)
            .ThenInclude(season => season.Episodes)
            .AsSplitQuery()
            .FirstOrDefaultAsync(s => s.Id == id);
        return show == null ? NotFound() : Ok(show);
    }

    [HttpPost("prompt")]
    public async Task<ActionResult> SetPrompt([FromBody] MediaPromptRequest request)
    {
        string? glossary = string.IsNullOrWhiteSpace(request.Glossary) ? null : request.Glossary;
        string? promptOverride = string.IsNullOrWhiteSpace(request.PromptOverride) ? null : request.PromptOverride;
        switch (request.MediaType)
        {
            case MediaType.Show:
                Show? show = await _dbContext.Shows.FindAsync(request.Id);
                if (show == null)
                {
                    return NotFound();
                }

                show.Glossary = glossary;
                show.PromptOverride = promptOverride;
                break;
            case MediaType.Movie:
                Movie? movie = await _dbContext.Movies.FindAsync(request.Id);
                if (movie == null)
                {
                    return NotFound();
                }

                movie.Glossary = glossary;
                movie.PromptOverride = promptOverride;
                break;
            default:
                return BadRequest(new { message = "Only shows and movies support a glossary and prompt override" });
        }

        await _dbContext.SaveChangesAsync();
        return Ok();
    }
}
