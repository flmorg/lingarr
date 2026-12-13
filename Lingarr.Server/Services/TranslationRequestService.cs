using DeepL;
using Hangfire;
using Hangfire.Common;
using Lingarr.Contracts.Exceptions;
using Lingarr.Contracts.Models;
using Lingarr.Contracts.Translation;
using Lingarr.Core.Data;
using Lingarr.Core.Entities;
using Lingarr.Core.Enum;
using Lingarr.Core.Configuration;
using Lingarr.Server.Exceptions;
using Lingarr.Server.Hubs;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Interfaces.Services.Translation;
using Lingarr.Server.Jobs;
using Lingarr.Server.Models;
using Lingarr.Server.Models.Api;
using Lingarr.Server.Models.Batch.Response;
using Lingarr.Server.Models.FileSystem;
using Lingarr.Server.Models.TranslationRequests;
using Lingarr.Server.Services.Retranslation;
using Lingarr.Server.Services.Subtitle;
using System.Linq.Expressions;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Lingarr.Server.Services;

public class TranslationRequestService : ITranslationRequestService
{
    private readonly LingarrDbContext _dbContext;
    private readonly IBackgroundJobClient _backgroundJobClient;
    private readonly IHubContext<TranslationRequestsHub> _hubContext;
    private readonly IProgressService _progressService;
    private readonly ISettingService _settingService;
    private readonly ISubtitleService _subtitleService;
    private readonly ITranslationRequestEventService _eventService;
    private readonly IAsyncTranslationJobRegistry _asyncTranslationJobs;
    private readonly ILogger<TranslationRequestService> _logger;

    public TranslationRequestService(
        LingarrDbContext dbContext,
        IBackgroundJobClient backgroundJobClient,
        IHubContext<TranslationRequestsHub> hubContext,
        IProgressService progressService,
        ISettingService settingService,
        ISubtitleService subtitleService,
        ITranslationRequestEventService eventService,
        IAsyncTranslationJobRegistry asyncTranslationJobs,
        ILogger<TranslationRequestService> logger)
    {
        _dbContext = dbContext;
        _hubContext = hubContext;
        _backgroundJobClient = backgroundJobClient;
        _progressService = progressService;
        _settingService = settingService;
        _subtitleService = subtitleService;
        _eventService = eventService;
        _asyncTranslationJobs = asyncTranslationJobs;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<TranslationRequestEventsResponse?> GetTranslationRequestEvents(int id)
    {
        TranslationRequest? request = await _dbContext.TranslationRequests.FindAsync(id);
        if (request == null)
        {
            return null;
        }

        List<TranslationRequestEvent> events = await _eventService.GetEvents(id);

        return new TranslationRequestEventsResponse
        {
            Status = request.Status,
            Progress = request.Status == TranslationStatus.Completed ? 100 : request.Progress,
            CompletedAt = request.CompletedAt,
            ErrorMessage = request.ErrorMessage,
            ProcessedLines = request.ProcessedLines,
            TotalLines = request.TotalLines,
            JobType = request.JobType,
            Events = events.Select(translationRequestEvent => new TranslationRequestEventDetail
            {
                Id = translationRequestEvent.Id,
                Status = translationRequestEvent.Status,
                Message = translationRequestEvent.Message,
                CreatedAt = translationRequestEvent.CreatedAt
            }).ToList()
        };
    }

    /// <inheritdoc />
    public async Task<TranslationRequestDetail?> GetTranslationRequest(int id)
    {
        var request = await _dbContext.TranslationRequests.FindAsync(id);
        if (request == null)
        {
            return null;
        }

        var events = await _eventService.GetEvents(id);

        var translationRequestLines = await _dbContext.TranslationRequestLines
            .Where(translationRequestLine => translationRequestLine.TranslationRequestId == id)
            .OrderBy(translationRequestLine => translationRequestLine.Position)
            .ThenBy(translationRequestLine => translationRequestLine.Id)
            .Select(translationRequestLine => new TranslationRequestSubtitleLines
            {
                Position = translationRequestLine.Position,
                Source = translationRequestLine.Source,
                Target = translationRequestLine.Target,
                Service = translationRequestLine.Service,
                ProofreadChanged = translationRequestLine.ProofreadChanged,
                PreviousTarget = translationRequestLine.PreviousTarget
            })
            .ToListAsync();
        translationRequestLines = translationRequestLines
            .GroupBy(translationRequestLine => translationRequestLine.Position)
            .Select(group => group.Last())
            .ToList();
        await TranslationLineTimings.Apply(
            _subtitleService,
            request.SubtitleToTranslate,
            translationRequestLines,
            _logger);
        
        return new TranslationRequestDetail
        {
            Id = request.Id,
            JobId = request.JobId,
            MediaId = request.MediaId,
            Title = request.Title,
            SourceLanguage = request.SourceLanguage,
            TargetLanguage = request.TargetLanguage,
            SubtitleToTranslate = request.SubtitleToTranslate,
            TranslatedSubtitle = request.TranslatedSubtitle,
            MediaType = request.MediaType,
            Status = request.Status,
            CompletedAt = request.CompletedAt,
            ErrorMessage = request.ErrorMessage,
            StackTrace = request.StackTrace,
            ProofreadChangedLines = request.ProofreadChangedLines,
            ProofreadCheckedLines = request.ProofreadCheckedLines,
            JobType = request.JobType,
            Progress = request.Status == TranslationStatus.Completed ? 100 : request.Progress,
            ProcessedLines = request.ProcessedLines,
            TotalLines = request.TotalLines,
            CreatedAt = request.CreatedAt,
            UpdatedAt = request.UpdatedAt,
            Events = events.Select(translationRequestEvent => new TranslationRequestEventDetail
            {
                Id = translationRequestEvent.Id,
                Status = translationRequestEvent.Status,
                Message = translationRequestEvent.Message,
                CreatedAt = translationRequestEvent.CreatedAt
            }).ToList(),
            Lines = translationRequestLines.Count > 0 ? translationRequestLines : []
        };
    }

    /// <inheritdoc />
    public async Task<bool> IsSubtitlePathAllowed(TranslateAbleSubtitle translateAbleSubtitle)
    {
        if (string.IsNullOrWhiteSpace(translateAbleSubtitle.SubtitlePath))
        {
            return false;
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(translateAbleSubtitle.SubtitlePath);
        }
        catch (Exception)
        {
            return false;
        }

        if (!SubtitleService.SupportedExtensions.Contains(Path.GetExtension(fullPath).ToLowerInvariant()))
        {
            return false;
        }

        string?[] mediaFolders;
        switch (translateAbleSubtitle.MediaType)
        {
            case MediaType.Movie:
                mediaFolders = await _dbContext.Movies
                    .Where(movie => movie.Id == translateAbleSubtitle.MediaId)
                    .Select(movie => movie.Path)
                    .ToArrayAsync();
                break;
            case MediaType.Episode:
                mediaFolders = await _dbContext.Episodes
                    .Where(episode => episode.Id == translateAbleSubtitle.MediaId)
                    .Select(episode => string.IsNullOrEmpty(episode.Path) ? episode.Season.Path : episode.Path)
                    .ToArrayAsync();
                break;
            default:
                return false;
        }

        foreach (string? mediaFolder in mediaFolders)
        {
            if (string.IsNullOrWhiteSpace(mediaFolder))
            {
                continue;
            }

            string folder = Path.GetFullPath(mediaFolder)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (fullPath.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc />
    public async Task<int> CreateRequest(TranslateAbleSubtitle translateAbleSubtitle)
    {
        var mediaTitle = await FormatMediaTitle(translateAbleSubtitle.MediaId, translateAbleSubtitle.MediaType);
        var translationRequest = new TranslationRequest
        {
            MediaId = translateAbleSubtitle.MediaId,
            Title = mediaTitle,
            SourceLanguage = translateAbleSubtitle.SourceLanguage,
            TargetLanguage = translateAbleSubtitle.TargetLanguage,
            SubtitleToTranslate = translateAbleSubtitle.SubtitlePath,
            MediaType = translateAbleSubtitle.MediaType,
            Status = TranslationStatus.Pending
        };

        return await EnqueueRequest(translationRequest, translateAbleSubtitle.IsPriority);
    }

    private async Task<int> EnqueueRequest(TranslationRequest translationRequest, bool isPriority)
    {
        if (translationRequest.SubtitleToTranslate != null)
        {
            var existing = await _dbContext.TranslationRequests
                .Where(activeRequest =>
                    activeRequest.SubtitleToTranslate == translationRequest.SubtitleToTranslate &&
                    activeRequest.TargetLanguage == translationRequest.TargetLanguage &&
                    new[]
                        {
                            TranslationStatus.Pending, 
                            TranslationStatus.InProgress
                        }.Contains(activeRequest.Status))
                .Select(activeRequest => new { activeRequest.Id })
                .FirstOrDefaultAsync();

            if (existing != null)
            {
                _logger.LogInformation(
                    "Duplicate translation request skipped for '{Subtitle}' -> '{Language}' (existing id {Id}).",
                    translationRequest.SubtitleToTranslate, translationRequest.TargetLanguage, existing.Id);
                return existing.Id;
            }
        }

        // Create a new TranslationRequest to not keep ID and JobID
        var translationRequestCopy = new TranslationRequest
        {
            MediaId = translationRequest.MediaId,
            Title = translationRequest.Title,
            SourceLanguage = translationRequest.SourceLanguage,
            TargetLanguage = translationRequest.TargetLanguage,
            SubtitleToTranslate = translationRequest.SubtitleToTranslate,
            MediaType = translationRequest.MediaType,
            Status = TranslationStatus.Pending,
            JobType = TranslationJobType.Translation,
            IsPriority = isPriority
        };

        _dbContext.TranslationRequests.Add(translationRequestCopy);
        await _dbContext.SaveChangesAsync();
        await _eventService.LogEvent(translationRequestCopy.Id, TranslationStatus.Pending);

        await EnqueueJob<TranslationJob>(translationRequestCopy, job =>
            job.Execute(translationRequestCopy, CancellationToken.None));

        await UpdateActiveCount();

        return translationRequestCopy.Id;
    }
    
    /// <inheritdoc />
    public async Task CreateBulkRequest(BulkTranslateRequest request)
    {
        var sourceLanguages = await _settingService.GetSettingAsJson<SourceLanguage>(
            SettingKeys.Translation.SourceLanguages
            );
        var sourceCodes = sourceLanguages
            .Select(sourceLanguage => sourceLanguage.Code)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var targetLanguages = await _settingService.GetSettingAsJson<TargetLanguage>(
            SettingKeys.Translation.TargetLanguages
            );
        var targetCodes = targetLanguages
            .Select(targetLanguage => targetLanguage.Code)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var ignoreCaptions = await _settingService.GetSetting(SettingKeys.Translation.IgnoreCaptions) ?? "false";
        var firstTargetOnly = await _settingService.GetSetting(SettingKeys.Translation.FirstTargetOnly) ?? "false";

        switch (request.MediaType)
        {
            case MediaType.Movie:
                var movies = await _dbContext.Movies
                    .Where(movie => request.MediaIds.Contains(movie.Id))
                    .ToListAsync();

                foreach (var movie in movies)
                {
                    if (movie.Path == null)
                    {
                        _logger.LogInformation("Bulk: skipping movie {Id} — path is null", movie.Id);
                        continue;
                    }
                    await ProcessMediaSubtitles(
                        movie.Path, 
                        movie.FileName, 
                        movie.Id, 
                        MediaType.Movie,
                        request.TargetLanguage, 
                        sourceCodes, 
                        targetCodes,
                        ignoreCaptions,
                        firstTargetOnly);
                }
                break;

            case MediaType.Show:
                var shows = await _dbContext.Shows
                    .Include(show => show.Seasons)
                    .ThenInclude(season => season.Episodes)
                    .Where(show => request.MediaIds.Contains(show.Id))
                    .ToListAsync();

                foreach (var show in shows)
                {
                    foreach (var season in show.Seasons)
                    {
                        if (string.IsNullOrEmpty(season.Path))
                        {
                            continue;
                        }

                        foreach (var episode in season.Episodes)
                        {
                            if (string.IsNullOrEmpty(episode.FileName) || string.IsNullOrEmpty(episode.Path))
                            {
                                continue;
                            }
                            await ProcessMediaSubtitles(
                                season.Path, 
                                episode.FileName, 
                                episode.Id, 
                                MediaType.Episode,
                                request.TargetLanguage,
                                sourceCodes, 
                                targetCodes,
                                ignoreCaptions,
                                firstTargetOnly);
                        }
                    }
                }
                break;

            case MediaType.Season:
                var requestedSeasons = await _dbContext.Seasons
                    .Include(season => season.Episodes)
                    .Where(season => request.MediaIds.Contains(season.Id))
                    .ToListAsync();

                foreach (var season in requestedSeasons)
                {
                    if (string.IsNullOrEmpty(season.Path))
                    {
                        continue;
                    }

                    foreach (var episode in season.Episodes)
                    {
                        await ProcessMediaSubtitles(
                            season.Path,
                            episode.FileName,
                            episode.Id,
                            MediaType.Episode,
                            request.TargetLanguage,
                            sourceCodes,
                            targetCodes,
                            ignoreCaptions,
                            firstTargetOnly);
                    }
                }
                break;

            case MediaType.Episode:
                var requestedEpisodes = await _dbContext.Episodes
                    .Include(episode => episode.Season)
                    .Where(episode => request.MediaIds.Contains(episode.Id))
                    .ToListAsync();

                foreach (var episode in requestedEpisodes)
                {
                    if (string.IsNullOrEmpty(episode.Season.Path))
                    {
                        continue;
                    }

                    await ProcessMediaSubtitles(
                        episode.Season.Path,
                        episode.FileName,
                        episode.Id,
                        MediaType.Episode,
                        request.TargetLanguage,
                        sourceCodes,
                        targetCodes,
                        ignoreCaptions,
                        firstTargetOnly);
                }
                break;
        }
    }

    /// <summary>
    /// Discovers subtitles for a media item, resolves the source subtitle, and creates a translation request.
    /// </summary>
    private async Task ProcessMediaSubtitles(
        string path, 
        string? fileName, 
        int mediaId, 
        MediaType mediaType,
        string targetLanguage, 
        List<string> sourceCodes, 
        List<string> targetCodes,
        string ignoreCaptions,
        string firstTargetOnly)
    {
        if (string.IsNullOrEmpty(fileName))
        {
            _logger.LogDebug("Bulk: skipping mediaId {MediaId} — fileName is empty", mediaId);
            return;
        }

        var subtitles = await _subtitleService.GetSubtitles(path, fileName);
        var selected = _subtitleService.SelectSourceSubtitle(subtitles, sourceCodes);
        if (selected == null)
        {
            _logger.LogDebug("Bulk: skipping mediaId {MediaId} — no source subtitle found (sourceCodes: {SourceCodes}, available: {Available})",
                mediaId, string.Join(", ", sourceCodes),
                string.Join(", ", subtitles.Select(s => s.Language)));
            return;
        }

        if (_subtitleService.TargetSubtitleExists(subtitles, targetLanguage, selected.Subtitle, ignoreCaptions == "true"))
        {
            _logger.LogDebug("Bulk: skipping mediaId {MediaId} — matching target subtitle {Target} already exists",
                mediaId, targetLanguage);
            return;
        }

        if (firstTargetOnly == "true" && targetCodes.Contains(targetLanguage, StringComparer.OrdinalIgnoreCase))
        {
            var existingTargetCode = targetCodes.FirstOrDefault(targetCode =>
                _subtitleService.TargetSubtitleExists(subtitles, targetCode, selected.Subtitle, ignoreCaptions == "true"));
            if (existingTargetCode != null)
            {
                _logger.LogDebug("Bulk: skipping mediaId {MediaId} because target subtitle {Existing} exists and only the first target language is translated",
                    mediaId, existingTargetCode);
                return;
            }
        }

        await CreateRequest(new TranslateAbleSubtitle
        {
            MediaId = mediaId,
            MediaType = mediaType,
            SubtitlePath = selected.Subtitle.Path,
            TargetLanguage = targetLanguage,
            SourceLanguage = selected.SourceLanguage,
            SubtitleFormat = selected.Subtitle.Format,
            IsPriority = true
        });
    }

    /// <inheritdoc />
    public Task<List<ActiveTranslation>> GetActiveTranslations()
    {
        return _dbContext.TranslationRequests
            .Where(translationRequest =>
                translationRequest.Status == TranslationStatus.Pending ||
                translationRequest.Status == TranslationStatus.InProgress)
            .Select(translationRequest => new ActiveTranslation
            {
                MediaId = translationRequest.MediaId,
                MediaType = translationRequest.MediaType,
                Status = translationRequest.Status
            })
            .ToListAsync();
    }

    /// <inheritdoc />
    public async Task<List<ActiveTranslation>> UpdateActiveCount()
    {
        var activeTranslations = await GetActiveTranslations();
        await _hubContext.Clients.Group("TranslationRequests")
            .SendAsync("ActiveTranslations", activeTranslations);
        await NotifyRequestsChanged();

        return activeTranslations;
    }
    
    private Task NotifyRequestsChanged()
    {
        return _hubContext.Clients.Group("TranslationRequests").SendAsync("RequestsChanged");
    }

    /// <inheritdoc />
    public async Task<string?> CancelTranslationRequest(TranslationRequest cancelRequest)
    {
        var translationRequest = await _dbContext.TranslationRequests.FirstOrDefaultAsync(
            translationRequest => translationRequest.Id == cancelRequest.Id);
        if (translationRequest == null)
        {
            return null;
        }

        if (translationRequest.JobId != null)
        {
            _backgroundJobClient.Delete(translationRequest.JobId);
        }
        else
        {
            await _asyncTranslationJobs.CancelAsync(translationRequest.Id);
        }

        if (translationRequest.JobType == TranslationJobType.Proofread &&
            !string.IsNullOrEmpty(translationRequest.TranslatedSubtitle))
        {
            translationRequest.Status = TranslationStatus.Completed;
            translationRequest.ErrorMessage = null;
            await _dbContext.SaveChangesAsync();
            await _eventService.LogEvent(translationRequest.Id, TranslationStatus.Cancelled, "Proofread was cancelled");
            await UpdateActiveCount();
            await _progressService.Emit(translationRequest, 100);

            return $"Translation request with id {cancelRequest.Id} has been cancelled";
        }

        translationRequest.CompletedAt = DateTimeOffset.UtcNow;
        translationRequest.Status = TranslationStatus.Cancelled;
        translationRequest.ErrorMessage = "Translation was cancelled";
        await _dbContext.SaveChangesAsync();
        await _eventService.LogEvent(translationRequest.Id, TranslationStatus.Cancelled, "Translation was cancelled");
        await UpdateActiveCount();
        await _progressService.Emit(translationRequest, 0);

        return $"Translation request with id {cancelRequest.Id} has been cancelled";
    }
    
    /// <inheritdoc />
    public async Task<string?> RemoveTranslationRequest(TranslationRequest cancelRequest)
    {
        var translationRequest = await _dbContext.TranslationRequests.FirstOrDefaultAsync(
            translationRequest => translationRequest.Id == cancelRequest.Id);
        if (translationRequest == null)
        {
            return null;
        }

        if (translationRequest.Status is TranslationStatus.Pending or TranslationStatus.InProgress)
        {
            await CancelTranslationRequest(translationRequest);
        }

        await ClearMediaHash(translationRequest);
        _dbContext.TranslationRequests.Remove(translationRequest);
        await _dbContext.SaveChangesAsync();
        await NotifyRequestsChanged();
        
        return $"Translation request with id {cancelRequest.Id} has been removed";
    }

    /// <inheritdoc />
    public async Task<string?> RetryTranslationRequest(TranslationRequest retryRequest)
    {
        var translationRequest = await _dbContext.TranslationRequests.FirstOrDefaultAsync(
            translationRequest => translationRequest.Id == retryRequest.Id);
        if (translationRequest == null)
        {
            return null;
        }


        var newTranslationRequestId = await EnqueueRequest(translationRequest, true);
        return $"Translation request with id {retryRequest.Id} has been restarted, new job id {newTranslationRequestId}";
    }

    /// <inheritdoc />
    public async Task<string?> ResumeTranslationRequest(TranslationRequest resumeRequest)
    {
        var translationRequest = await _dbContext.TranslationRequests.FirstOrDefaultAsync(
            tr => tr.Id == resumeRequest.Id);
        if (translationRequest == null)
        {
            return null;
        }

        var resumable = new[]
        {
            TranslationStatus.Failed,
            TranslationStatus.Cancelled,
            TranslationStatus.Interrupted
        };
        if (!resumable.Contains(translationRequest.Status))
        {
            _logger.LogInformation(
                "Resume skipped for request {Id}: status {Status} is not resumable.",
                translationRequest.Id, translationRequest.Status);
            return null;
        }

        translationRequest.Status = TranslationStatus.Pending;
        translationRequest.ErrorMessage = null;
        translationRequest.StackTrace = null;
        translationRequest.CompletedAt = null;
        translationRequest.JobType = TranslationJobType.Translation;
        translationRequest.IsPriority = true;
        await _dbContext.SaveChangesAsync();
        await _eventService.LogEvent(translationRequest.Id, TranslationStatus.Pending, "Resumed");

        var jobId = await EnqueueJob<TranslationJob>(translationRequest, job =>
            job.Execute(translationRequest, CancellationToken.None));
        await UpdateActiveCount();

        return $"Translation request with id {resumeRequest.Id} has been resumed, new job id {jobId}";
    }
    

    /// <inheritdoc />
    public async Task<string?> RunNextTranslationRequest(TranslationRequest runNextRequest)
    {
        var translationRequest = await _dbContext.TranslationRequests.FirstOrDefaultAsync(
            candidate => candidate.Id == runNextRequest.Id);
        if (translationRequest == null || translationRequest.Status != TranslationStatus.Pending)
        {
            return null;
        }

        if (translationRequest.JobId != null)
        {
            _backgroundJobClient.Delete(translationRequest.JobId);
        }

        translationRequest.IsPriority = true;
        await _dbContext.SaveChangesAsync();

        string jobId = translationRequest.JobType == TranslationJobType.Proofread
            ? await EnqueueJob<ProofreadJob>(translationRequest, job =>
                job.Execute(translationRequest, CancellationToken.None))
            : await EnqueueJob<TranslationJob>(translationRequest, job =>
                job.Execute(translationRequest, CancellationToken.None));
        await UpdateActiveCount();

        return $"Translation request with id {runNextRequest.Id} moved to the priority queue, new job id {jobId}";
    }


    /// <inheritdoc />
    public async Task<TranslationRequest> UpdateTranslationRequest(TranslationRequest translationRequest,
        TranslationStatus status, string? jobId = null)
    {
        var request = await _dbContext.TranslationRequests.FindAsync(translationRequest.Id);
        if (request == null)
        {
            throw new NotFoundException($"TranslationRequest with ID {translationRequest.Id} not found.");
        }

        if (jobId != null)
        {
            request.JobId = jobId;
        }
        request.Status = status;
        await _dbContext.SaveChangesAsync();

        return request;
    }

    /// <inheritdoc />
    public async Task<TranslationRequest> FailTranslationRequest(TranslationRequest translationRequest,
        Exception exception, string? jobId = null)
    {
        var request = await UpdateTranslationRequest(translationRequest, TranslationStatus.Failed, jobId);
        request.ErrorMessage = exception.Message;
        request.StackTrace = exception.ToString();
        await _dbContext.SaveChangesAsync();
        await _eventService.LogEvent(request.Id, TranslationStatus.Failed, exception.Message);

        return request;
    }

    /// <summary>
    /// Enqueues the job for a request and stores its job id. When Hangfire cannot create the job the
    /// request is marked Failed with the cause, so it never stays Pending without a job.
    /// </summary>
    public async Task<string> EnqueueJob<TJob>(TranslationRequest request, Expression<Func<TJob, Task>> job)
    {
        try
        {
            request.QueuedAt = DateTimeOffset.UtcNow;
            var jobId = _backgroundJobClient.Enqueue(job);
            await UpdateTranslationRequest(request, TranslationStatus.Pending, jobId);
            return jobId;
        }
        catch (BackgroundJobClientException ex)
        {
            await FailTranslationRequest(request, ex.GetBaseException());
            throw;
        }
    }

    /// <inheritdoc />
    public async Task ResumeTranslationRequests()
    {
        var requests = await _dbContext.TranslationRequests
            .Where(tr => tr.Status == TranslationStatus.Pending || 
                         tr.Status == TranslationStatus.InProgress)
            .ToListAsync();

        var monitoringApi = JobStorage.Current.GetMonitoringApi();
        var queuedJobs = new[] { TranslationQueues.Priority, TranslationQueues.Standard }
            .SelectMany(queue => monitoringApi.EnqueuedJobs(queue, 0, int.MaxValue)
                .Select(queuedJob => new KeyValuePair<string, Job?>(queuedJob.Key, queuedJob.Value?.Job)))
            .Concat(monitoringApi.ScheduledJobs(0, int.MaxValue)
                .Select(scheduledJob => new KeyValuePair<string, Job?>(scheduledJob.Key, scheduledJob.Value?.Job)));
        var queuedJobIds = queuedJobs
            .Select(queuedJob => new
            {
                JobId = queuedJob.Key,
                Request = queuedJob.Value?.Args?.FirstOrDefault() as TranslationRequest
            })
            .Where(queuedJob => queuedJob.Request != null)
            .ToLookup(queuedJob => queuedJob.Request!.Id, queuedJob => queuedJob.JobId);

        foreach (var request in requests)
        {
            if (request.JobType == TranslationJobType.Proofread &&
                !string.IsNullOrEmpty(request.TranslatedSubtitle))
            {
                await _eventService.LogEvent(request.Id, TranslationStatus.Interrupted,
                    "Proofread did not finish, translation is unchanged");
                await UpdateTranslationRequest(request, TranslationStatus.Completed);
                continue;
            }

            if (request.JobId == null)
            {
                // Async translation job. Set as Interrupted and don't run
                // Those cannot be resumed
                await UpdateTranslationRequest(request, TranslationStatus.Interrupted);
                await _eventService.LogEvent(request.Id, TranslationStatus.Interrupted);
                continue;
            }

            foreach (var queuedJobId in queuedJobIds[request.Id])
            {
                BackgroundJob.Delete(queuedJobId);
                _logger.LogWarning(
                    "Removed queued translation job {JobId} for request {RequestId} before resuming.",
                    queuedJobId, request.Id);
            }

            await EnqueueJob<TranslationJob>(request, job =>
                job.Execute(request, CancellationToken.None));
        }
    }
    
    /// <inheritdoc />
    public async Task<PagedResult<TranslationRequestListItem>> GetTranslationRequests(
        string? searchQuery,
        string? orderBy,
        bool ascending,
        int pageNumber,
        int pageSize,
        IReadOnlyCollection<TranslationStatus>? statuses = null)
    {
        var query = _dbContext.TranslationRequests.AsQueryable();

        if (statuses is { Count: > 0 })
        {
            query = query.Where(translationRequest => statuses.Contains(translationRequest.Status));
        }

        if (!string.IsNullOrEmpty(searchQuery))
        {
            string escaped = searchQuery.ToLower()
                .Replace("\\", "\\\\")
                .Replace("%", "\\%")
                .Replace("_", "\\_");
            string pattern = $"%{escaped}%";
            query = query.Where(translationRequest =>
                EF.Functions.Like(translationRequest.Title.ToLower(), pattern, "\\"));
        }
    
        query = orderBy switch
        {
            "Title" => ascending 
                ? query.OrderBy(m => m.Title) 
                : query.OrderByDescending(m => m.Title),
            "CompletedAt" => ascending
                ? query.OrderBy(tr => tr.CompletedAt)
                : query.OrderByDescending(tr => tr.CompletedAt),
            _ => ascending
                ? query.OrderBy(tr => tr.CreatedAt)
                : query.OrderByDescending(tr => tr.CreatedAt)
        };
        
        var totalCount = await query.CountAsync();
        var requests = await query
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        Dictionary<int, DateTimeOffset> startedAt = await TranslationQueueQueries.GetStartedAt(
            _dbContext,
            requests.Select(request => request.Id).ToList());
        Dictionary<int, int> queuePositions = requests.Any(request => request.Status == TranslationStatus.Pending)
            ? await TranslationQueueQueries.GetQueuePositions(_dbContext)
            : [];

        return new PagedResult<TranslationRequestListItem>
        {
            Items = requests.Select(request => new TranslationRequestListItem
            {
                Id = request.Id,
                JobId = request.JobId,
                MediaId = request.MediaId,
                Title = request.Title,
                SourceLanguage = request.SourceLanguage,
                TargetLanguage = request.TargetLanguage,
                SubtitleToTranslate = request.SubtitleToTranslate,
                TranslatedSubtitle = request.TranslatedSubtitle,
                MediaType = request.MediaType,
                Status = request.Status,
                JobType = request.JobType,
                Progress = request.Progress,
                ProcessedLines = request.ProcessedLines,
                TotalLines = request.TotalLines,
                CreatedAt = request.CreatedAt,
                UpdatedAt = request.UpdatedAt,
                StartedAt = startedAt.TryGetValue(request.Id, out DateTimeOffset started) ? started : null,
                CompletedAt = request.CompletedAt,
                ErrorMessage = request.ErrorMessage,
                ProofreadChangedLines = request.ProofreadChangedLines,
                ProofreadCheckedLines = request.ProofreadCheckedLines,
                IsPriority = request.IsPriority,
                QueuePosition = queuePositions.TryGetValue(request.Id, out int position) ? position : null
            }).ToList(),
            TotalCount = totalCount,
            PageNumber = pageNumber,
            PageSize = pageSize
        };
    }
    
    /// <inheritdoc />
    public async Task ClearMediaHash(TranslationRequest translationRequest)
    {
        if (translationRequest.MediaId.HasValue)
        {
            switch (translationRequest.MediaType)
            {
                case MediaType.Movie:
                    var movie = await _dbContext.Movies.FirstOrDefaultAsync(m => m.Id == translationRequest.MediaId.Value);
                    if (movie != null)
                    {
                        movie.MediaHash = string.Empty;
                    }
                    break;
                
                case MediaType.Episode:
                    var episode = await _dbContext.Episodes.FirstOrDefaultAsync(e => e.Id == translationRequest.MediaId.Value);
                    if (episode != null)
                    {
                        episode.MediaHash = string.Empty;
                    }
                    break;
            }
            await _dbContext.SaveChangesAsync();
        }
    }


    /// <summary>
    /// Formats the media title based on the media type and ID.
    /// </summary>
    /// <param name="mediaId">The internal media ID (Movie or Episode primary key)</param>
    /// <param name="mediaType">The type of media (Movie or Episode)</param>
    public async Task<string> FormatMediaTitle(int mediaId, MediaType mediaType)
    {
        switch (mediaType)
        {
            case MediaType.Movie:
                var movie = await _dbContext.Movies
                    .FirstOrDefaultAsync(m => m.Id == mediaId);
                return movie?.Title ?? "Unknown Movie";

            case MediaType.Episode:
                var episode = await _dbContext.Episodes
                    .Include(e => e.Season)
                    .ThenInclude(s => s.Show)
                    .FirstOrDefaultAsync(e => e.Id == mediaId);

                if (episode == null)
                    return "Unknown Episode";

                // Format: "Show Title - S01E02 - Episode Title"
                return $"{episode.Season.Show.Title} - " +
                       $"S{episode.Season.SeasonNumber:D2}E{episode.EpisodeNumber:D2} - " +
                       $"{episode.Title}";

            default:
                throw new ArgumentException($"Unsupported media type: {mediaType}");
        }
    }
}