using Lingarr.Core.Configuration;
using Lingarr.Core.Data;
using Lingarr.Core.Entities;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Models;
using Lingarr.Server.Models.Api;
using Lingarr.Server.Models.FileSystem;
using Microsoft.EntityFrameworkCore;

namespace Lingarr.Server.Services;

public class ShowCoverageService : IShowCoverageService
{
    private readonly LingarrDbContext _dbContext;
    private readonly ISubtitleService _subtitleService;
    private readonly ISettingService _settingService;

    public ShowCoverageService(
        LingarrDbContext dbContext,
        ISubtitleService subtitleService,
        ISettingService settingService)
    {
        _dbContext = dbContext;
        _subtitleService = subtitleService;
        _settingService = settingService;
    }

    public async Task<List<ShowCoverage>> GetCoverage(IReadOnlyCollection<int> showIds)
    {
        List<string> targetCodes = (await _settingService.GetSettingAsJson<TargetLanguage>(
                SettingKeys.Translation.TargetLanguages))
            .Select(targetLanguage => targetLanguage.Code)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        List<Show> shows = await _dbContext.Shows
            .AsNoTrackingWithIdentityResolution()
            .Include(show => show.Seasons)
            .ThenInclude(season => season.Episodes)
            .Where(show => showIds.Contains(show.Id))
            .ToListAsync();

        List<ShowCoverage> result = new();
        foreach (Show show in shows)
        {
            ShowCoverage showCoverage = new() { ShowId = show.Id };
            Dictionary<string, int> showCovered = targetCodes.ToDictionary(code => code, _ => 0);
            foreach (Season season in show.Seasons)
            {
                SeasonCoverage seasonCoverage = await GetSeasonCoverage(season, targetCodes);
                showCoverage.Seasons.Add(seasonCoverage);
                showCoverage.TotalEpisodes += seasonCoverage.TotalEpisodes;
                foreach (LanguageCoverage language in seasonCoverage.Languages)
                {
                    showCovered[language.Language] += language.Covered;
                }
            }

            showCoverage.Languages = targetCodes
                .Select(code => new LanguageCoverage { Language = code, Covered = showCovered[code] })
                .ToList();
            result.Add(showCoverage);
        }

        return result;
    }

    private async Task<SeasonCoverage> GetSeasonCoverage(Season season, List<string> targetCodes)
    {
        List<string> fileNames = season.Episodes
            .Where(episode => !string.IsNullOrEmpty(episode.FileName))
            .Select(episode => episode.FileName!)
            .ToList();
        Dictionary<string, int> covered = targetCodes.ToDictionary(code => code, _ => 0);
        if (fileNames.Count > 0 && !string.IsNullOrEmpty(season.Path))
        {
            List<Subtitles> subtitles = await _subtitleService.GetAllSubtitles(season.Path);
            foreach (string fileName in fileNames)
            {
                HashSet<string> languages = subtitles
                    .Where(subtitle => subtitle.FileName == fileName
                                       || subtitle.FileName.StartsWith(fileName + "."))
                    .Select(subtitle => subtitle.Language)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (string code in targetCodes.Where(languages.Contains))
                {
                    covered[code]++;
                }
            }
        }

        return new SeasonCoverage
        {
            SeasonId = season.Id,
            TotalEpisodes = fileNames.Count,
            Languages = targetCodes
                .Select(code => new LanguageCoverage { Language = code, Covered = covered[code] })
                .ToList()
        };
    }
}
