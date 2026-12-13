using Lingarr.Core.Configuration;
using Lingarr.Core.Data;
using Lingarr.Core.Entities;
using Lingarr.Core.Enum;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Models;
using Lingarr.Server.Models.Api;
using Lingarr.Server.Models.FileSystem;
using Microsoft.EntityFrameworkCore;
using SourceLanguage = Lingarr.Contracts.Models.SourceLanguage;

namespace Lingarr.Server.Services;

public class MissingSubtitleService : IMissingSubtitleService
{
    private const int MaxItems = 1000;
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);
    private static readonly SemaphoreSlim ScanLock = new(1, 1);
    private static Snapshot? _snapshot;

    private readonly LingarrDbContext _dbContext;
    private readonly ISubtitleService _subtitleService;
    private readonly ISettingService _settingService;

    public MissingSubtitleService(
        LingarrDbContext dbContext,
        ISubtitleService subtitleService,
        ISettingService settingService)
    {
        _dbContext = dbContext;
        _subtitleService = subtitleService;
        _settingService = settingService;
    }

    public async Task<MissingSubtitleResult> GetMissing(int pageNumber, int pageSize, bool rescan)
    {
        Snapshot? snapshot = _snapshot;
        if (rescan || snapshot == null || DateTimeOffset.UtcNow - snapshot.ScannedAt > CacheDuration)
        {
            await ScanLock.WaitAsync();
            try
            {
                snapshot = _snapshot;
                if (rescan || snapshot == null || DateTimeOffset.UtcNow - snapshot.ScannedAt > CacheDuration)
                {
                    snapshot = await Scan();
                    _snapshot = snapshot;
                }
            }
            finally
            {
                ScanLock.Release();
            }
        }

        return new MissingSubtitleResult
        {
            Items = snapshot.Items.Skip((pageNumber - 1) * pageSize).Take(pageSize).ToList(),
            TotalCount = snapshot.Items.Count,
            PageNumber = pageNumber,
            PageSize = pageSize,
            Truncated = snapshot.Truncated,
            ScannedAt = snapshot.ScannedAt
        };
    }

    private async Task<Snapshot> Scan()
    {
        List<string> sourceCodes = (await _settingService.GetSettingAsJson<SourceLanguage>(
                SettingKeys.Translation.SourceLanguages))
            .Select(language => language.Code)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        List<string> targetCodes = (await _settingService.GetSettingAsJson<TargetLanguage>(
                SettingKeys.Translation.TargetLanguages))
            .Select(language => language.Code)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        bool ignoreCaptions = await _settingService.GetSetting(SettingKeys.Translation.IgnoreCaptions) == "true";
        bool firstTargetOnly = await _settingService.GetSetting(SettingKeys.Translation.FirstTargetOnly) == "true";

        List<MissingSubtitleItem> items = new();
        bool truncated = false;
        if (sourceCodes.Count > 0 && targetCodes.Count > 0)
        {
            List<Movie> movies = await _dbContext.Movies
                .AsNoTracking()
                .Where(movie => movie.Path != null && movie.FileName != null)
                .OrderBy(movie => movie.Title)
                .ToListAsync();
            foreach (Movie movie in movies)
            {
                List<Subtitles> subtitles = await _subtitleService.GetSubtitles(movie.Path!, movie.FileName!);
                AddIfMissing(items, subtitles, movie.Id, MediaType.Movie, movie.Title,
                    sourceCodes, targetCodes, ignoreCaptions, firstTargetOnly);
                if (items.Count >= MaxItems)
                {
                    truncated = true;
                    break;
                }
            }

            if (!truncated)
            {
                truncated = await ScanEpisodes(items, sourceCodes, targetCodes, ignoreCaptions, firstTargetOnly);
            }
        }

        return new Snapshot(items, truncated, DateTimeOffset.UtcNow);
    }

    private async Task<bool> ScanEpisodes(
        List<MissingSubtitleItem> items,
        List<string> sourceCodes,
        List<string> targetCodes,
        bool ignoreCaptions,
        bool firstTargetOnly)
    {
        List<Season> seasons = await _dbContext.Seasons
            .AsNoTrackingWithIdentityResolution()
            .Include(season => season.Show)
            .Include(season => season.Episodes)
            .Where(season => season.Path != null && season.Path != "")
            .OrderBy(season => season.Show.Title)
            .ThenBy(season => season.SeasonNumber)
            .ToListAsync();
        foreach (Season season in seasons)
        {
            List<Episode> episodes = season.Episodes
                .Where(episode => !string.IsNullOrEmpty(episode.FileName))
                .OrderBy(episode => episode.EpisodeNumber)
                .ToList();
            if (episodes.Count == 0)
            {
                continue;
            }

            List<Subtitles> seasonSubtitles = await _subtitleService.GetAllSubtitles(season.Path!);
            foreach (Episode episode in episodes)
            {
                List<Subtitles> subtitles = seasonSubtitles
                    .Where(subtitle => subtitle.FileName == episode.FileName
                                       || subtitle.FileName.StartsWith(episode.FileName + "."))
                    .ToList();
                string title = $"{season.Show.Title} - S{season.SeasonNumber:00}E{episode.EpisodeNumber:00} - {episode.Title}";
                AddIfMissing(items, subtitles, episode.Id, MediaType.Episode, title,
                    sourceCodes, targetCodes, ignoreCaptions, firstTargetOnly);
                if (items.Count >= MaxItems)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private void AddIfMissing(
        List<MissingSubtitleItem> items,
        List<Subtitles> subtitles,
        int mediaId,
        MediaType mediaType,
        string title,
        List<string> sourceCodes,
        List<string> targetCodes,
        bool ignoreCaptions,
        bool firstTargetOnly)
    {
        SelectedSourceSubtitle? selected = _subtitleService.SelectSourceSubtitle(subtitles, sourceCodes);
        if (selected == null)
        {
            return;
        }

        List<string> missing = targetCodes
            .Where(code => !_subtitleService.TargetSubtitleExists(subtitles, code, selected.Subtitle, ignoreCaptions))
            .ToList();
        if (firstTargetOnly && missing.Count < targetCodes.Count)
        {
            return;
        }

        if (missing.Count == 0)
        {
            return;
        }

        items.Add(new MissingSubtitleItem
        {
            MediaId = mediaId,
            MediaType = mediaType,
            Title = title,
            SourceLanguage = selected.SourceLanguage,
            MissingLanguages = firstTargetOnly ? [targetCodes[0]] : missing
        });
    }

    private sealed record Snapshot(List<MissingSubtitleItem> Items, bool Truncated, DateTimeOffset ScannedAt);
}
