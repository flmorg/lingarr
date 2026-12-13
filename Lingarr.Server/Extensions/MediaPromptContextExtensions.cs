using Lingarr.Core.Data;
using Lingarr.Core.Enum;
using Lingarr.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace Lingarr.Server.Extensions;

public static class MediaPromptContextExtensions
{
    public static async Task<MediaPromptContext?> GetMediaPromptContext(
        this LingarrDbContext dbContext,
        int? mediaId,
        MediaType mediaType,
        CancellationToken cancellationToken)
    {
        if (mediaId == null)
        {
            return null;
        }

        switch (mediaType)
        {
            case MediaType.Movie:
                return await dbContext.Movies
                    .Where(movie => movie.Id == mediaId)
                    .Select(movie => new MediaPromptContext
                    {
                        Glossary = movie.Glossary,
                        PromptOverride = movie.PromptOverride
                    })
                    .FirstOrDefaultAsync(cancellationToken);
            case MediaType.Episode:
                return await dbContext.Episodes
                    .Where(episode => episode.Id == mediaId)
                    .Select(episode => new MediaPromptContext
                    {
                        Glossary = episode.Season.Show.Glossary,
                        PromptOverride = episode.Season.Show.PromptOverride
                    })
                    .FirstOrDefaultAsync(cancellationToken);
            default:
                return null;
        }
    }
}
