using Hangfire;
using Lingarr.Core.Configuration;
using Lingarr.Core.Data;
using Lingarr.Core.Entities;
using Lingarr.Core.Enum;
using Lingarr.Core.Interfaces;
using Lingarr.Server.Filters;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Extensions;

namespace Lingarr.Server.Jobs;

public class AutomatedTranslationJob
{
    private readonly LingarrDbContext _dbContext;
    private readonly ILogger<AutomatedTranslationJob> _logger;
    private readonly IMediaSubtitleProcessor _mediaSubtitleProcessor;
    private readonly ISettingService _settingService;
    private readonly IScheduleService _scheduleService;
    private int _maxTranslationsPerRun = 10;
    private TimeSpan _defaultMovieAgeThreshold;
    private TimeSpan _defaultShowAgeThreshold;
    private Dictionary<string, string[]> _directoryListings = new();

    public AutomatedTranslationJob(
        LingarrDbContext dbContext,
        ILogger<AutomatedTranslationJob> logger,
        IMediaSubtitleProcessor mediaSubtitleProcessor,
        IScheduleService scheduleService,
        ISettingService settingService)
    {
        _dbContext = dbContext;
        _logger = logger;
        _settingService = settingService;
        _scheduleService = scheduleService;
        _mediaSubtitleProcessor = mediaSubtitleProcessor;
    }

    [DisableConcurrentExecution(timeoutInSeconds: 10 * 60)]
    [AutomaticRetry(Attempts = 0)]
    [Queue("translation")]
    public async Task Execute()
    {
        var jobName = JobContextFilter.GetCurrentJobTypeName();
        await _scheduleService.UpdateJobState(jobName, JobStatus.Processing.GetDisplayName());

        var settings = await _settingService.GetSettings([
            SettingKeys.Automation.AutomationEnabled,
            SettingKeys.Automation.TranslationCycle,
            SettingKeys.Automation.MaxTranslationsPerRun,
            SettingKeys.Automation.MovieAgeThreshold,
            SettingKeys.Automation.ShowAgeThreshold
        ]);

        if (settings[SettingKeys.Automation.AutomationEnabled] == "false")
        {
            _logger.LogInformation("Automation not enabled, skipping translation automation.");
            return;
        }

        int.TryParse(settings[SettingKeys.Automation.MaxTranslationsPerRun], out int maxTranslations);
        int.TryParse(settings[SettingKeys.Automation.MovieAgeThreshold], out int movieAgeThreshold);
        int.TryParse(settings[SettingKeys.Automation.ShowAgeThreshold], out int showAgeThreshold);

        _maxTranslationsPerRun = maxTranslations;
        _defaultMovieAgeThreshold = TimeSpan.FromHours(movieAgeThreshold);
        _defaultShowAgeThreshold = TimeSpan.FromHours(showAgeThreshold);

        var translationCycle = settings[SettingKeys.Automation.TranslationCycle] == "true" ? "movies" : "shows";
        _logger.LogInformation("Starting translation cycle for |Green|{translationCycle}|/Green|", translationCycle);

        var translationsPerformed = 0;
        switch (translationCycle)
        {
            case "movies":
                await _settingService.SetSetting(SettingKeys.Automation.TranslationCycle, "false");
                translationsPerformed += await ProcessMovies(_maxTranslationsPerRun);
                if (translationsPerformed < _maxTranslationsPerRun)
                {
                    await ProcessShows(_maxTranslationsPerRun - translationsPerformed);
                }

                break;
            case "shows":
                await _settingService.SetSetting(SettingKeys.Automation.TranslationCycle, "true");
                translationsPerformed += await ProcessShows(_maxTranslationsPerRun);
                if (translationsPerformed < _maxTranslationsPerRun)
                {
                    await ProcessMovies(_maxTranslationsPerRun - translationsPerformed);
                }

                break;
        }

        await _scheduleService.UpdateJobState(jobName, JobStatus.Succeeded.GetDisplayName());
    }

    private bool ShouldProcessMedia(IMedia media, MediaType mediaType, TimeSpan? customAgeThreshold = null)
    {
        if (media.Path == null)
        {
            return false;
        }

        var fileInfo = FindMediaFile(media);
        var fileAge = TimeSpan.Zero;
        if (fileInfo == null)
        {
            if (!media.DateAdded.HasValue)
            {
                return false;
            }

            fileAge = DateTimeOffset.UtcNow - media.DateAdded.Value;
        }
        else
        {
            fileAge = DateTimeOffset.UtcNow - new DateTimeOffset(fileInfo.LastWriteTimeUtc);
        }

        var threshold = customAgeThreshold ??
                        (mediaType == MediaType.Movie ? _defaultMovieAgeThreshold : _defaultShowAgeThreshold);

        var fileAgeHours = fileAge.TotalHours;
        var thresholdHours = threshold.TotalHours;
        if (fileAgeHours >= thresholdHours)
        {
            return true;
        }

        _logger.LogInformation(
            "Media {FileName} does not meet age threshold. Age: {Age} hours, Required: {Threshold} hours",
            media.FileName,
            fileAgeHours.ToString("F2"),
            thresholdHours.ToString("F2"));
        return false;
    }

    private async Task<int> ProcessMovies(int limit)
    {
        _logger.LogInformation("Movie Translation job initiated");

        var movies = await _dbContext.Movies
            .Where(movie => movie.IncludeInTranslation)
            .OrderBy(movie => movie.Id)
            .ToListAsync();

        if (!movies.Any())
        {
            _logger.LogInformation("No translatable movies found.");
            return 0;
        }
        
        // Instead of a random selection based on updatedAt, we will use a cycle so that all shows are processed.
        // Hopefully, this will prevent some shows from not being processed at all.
        var currentIndex = await GetProcessingIndex(SettingKeys.Automation.MovieProcessingIndex);
        if (currentIndex >= movies.Count)
        {
            currentIndex = 0;
            _logger.LogInformation("Movie processing cycle completed. Starting new cycle from the beginning.");
        }
        // Scan movies starting from `currentIndex` until we reach the maximum
        // number of translations or we processed all movies once; this ensures
        // we evaluate past the initial window when few items are eligible.
        _logger.LogInformation(
            "Processing up to {MaxTranslations} movies starting at {StartIndex} out of {TotalCount}",
            limit,
            currentIndex,
            movies.Count);

        var translationsInitiated = 0;
        var scannedMovies = 0;
        var index = currentIndex;

        while (translationsInitiated < limit && scannedMovies < movies.Count)
        {
            var movie = movies[index % movies.Count];
            try
            {
                TimeSpan? threshold = movie.TranslationAgeThreshold.HasValue
                    ? TimeSpan.FromHours(movie.TranslationAgeThreshold.Value)
                    : null;

                if (!ShouldProcessMedia(movie, MediaType.Movie, threshold))
                {
                    continue;
                }

                var isProcessed = await _mediaSubtitleProcessor.ProcessMedia(movie, MediaType.Movie);
                if (isProcessed)
                {
                    translationsInitiated++;
                }
            }
            catch (DirectoryNotFoundException)
            {
                _logger.LogWarning("Directory not found at path: |Red|{Path}|/Red|, skipping subtitle", movie.Path);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Error processing subtitles for movie at path: |Red|{Path}|/Red|, skipping subtitle",
                    movie.Path);
            }
            finally
            {
                index++;
                scannedMovies++;
            }
        }

        var newIndex = index % movies.Count;
        await SetProcessingIndex(SettingKeys.Automation.MovieProcessingIndex, newIndex);

        return translationsInitiated;
    }

    private async Task<int> ProcessShows(int limit)
    {
        _logger.LogInformation("Show Translation job initiated");

        var shows = await _dbContext.Shows
            .Where(show => show.IncludeInTranslation)
            .ToListAsync();

        List<int> showIds = shows.Select(show => show.Id).ToList();
        var seasons = await _dbContext.Seasons
            .Where(season => showIds.Contains(season.ShowId) && season.IncludeInTranslation)
            .ToListAsync();

        List<int> seasonIds = seasons.Select(season => season.Id).ToList();
        var episodes = await _dbContext.Episodes
            .Where(episode => seasonIds.Contains(episode.SeasonId) && episode.IncludeInTranslation)
            .OrderBy(e => e.Id)
            .ToListAsync();

        if (!episodes.Any())
        {
            _logger.LogInformation("No translatable shows found.");
            return 0;
        }

        // Instead of a random selection based on updatedAt, we will use a cycle so that all shows are processed.
        // Hopefully, this will prevent some shows from not being processed at all.
        var currentIndex = await GetProcessingIndex(SettingKeys.Automation.ShowProcessingIndex);
        if (currentIndex >= episodes.Count)
        {
            currentIndex = 0;
            _logger.LogInformation("Show processing cycle completed. Starting new cycle from the beginning.");
        }
        _logger.LogInformation(
            "Processing up to {MaxTranslations} episodes starting at {StartIndex} out of {TotalCount}",
            limit,
            currentIndex,
            episodes.Count);

        _directoryListings = new Dictionary<string, string[]>();
        Dictionary<int, Season> seasonsById = seasons.ToDictionary(season => season.Id);
        Dictionary<int, Show> showsById = shows.ToDictionary(show => show.Id);
        var translationsInitiated = 0;
        var scannedEpisodes = 0;
        var episodeIndex = currentIndex;

        while (translationsInitiated < limit && scannedEpisodes < episodes.Count)
        {
            var episode = episodes[episodeIndex % episodes.Count];

            try
            {
                seasonsById.TryGetValue(episode.SeasonId, out Season? season);
                Show? show = null;
                if (season != null)
                {
                    showsById.TryGetValue(season.ShowId, out show);
                }

                TimeSpan? threshold = null;
                if (show != null && show.TranslationAgeThreshold.HasValue)
                {
                    threshold = TimeSpan.FromHours(show.TranslationAgeThreshold.Value);
                }

                if (!ShouldProcessMedia(episode, MediaType.Episode, threshold))
                {
                    continue;
                }

                var isProcessed = await _mediaSubtitleProcessor.ProcessMedia(episode, MediaType.Episode);
                if (isProcessed)
                {
                    translationsInitiated++;
                }
            }
            catch (DirectoryNotFoundException)
            {
                _logger.LogWarning("Directory not found for show at path: |Red|{Path}|/Red|, skipping episode",
                    episode.Path);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Error processing subtitles for episode at path: |Red|{Path}|/Red|, skipping episode",
                    episode.Path);
            }
            finally
            {
                episodeIndex++;
                scannedEpisodes++;
            }
        }

        _directoryListings = new Dictionary<string, string[]>();
        var newIndex = episodeIndex % episodes.Count;
        await SetProcessingIndex(SettingKeys.Automation.ShowProcessingIndex, newIndex);

        return translationsInitiated;
    }

    private FileInfo? FindMediaFile(IMedia media)
    {
        if (string.IsNullOrEmpty(media.FileName) || !Directory.Exists(media.Path))
        {
            return null;
        }

        if (!_directoryListings.TryGetValue(media.Path!, out string[]? fileNames))
        {
            fileNames = Directory.EnumerateFiles(media.Path!).Select(file => Path.GetFileName(file)).ToArray();
            _directoryListings[media.Path!] = fileNames;
        }

        string? mediaFile = fileNames.FirstOrDefault(file =>
            file.StartsWith(media.FileName + ".", StringComparison.Ordinal) &&
            Path.GetFileNameWithoutExtension(file) == media.FileName &&
            !SubtitleService.SupportedExtensions.Contains(Path.GetExtension(file).ToLowerInvariant()));

        if (mediaFile == null)
        {
            return null;
        }

        return new FileInfo(Path.Combine(media.Path!, mediaFile));
    }

    private async Task<int> GetProcessingIndex(string key)
    {
        int.TryParse(await _settingService.GetSetting(key), out int currentIndex);
        return currentIndex;
    }

    private async Task SetProcessingIndex(string key, int value)
    {
        await _settingService.SetSetting(key, value.ToString());
    }
}
