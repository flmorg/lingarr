using Lingarr.Contracts.Exceptions;
using Lingarr.Contracts.Models;
using Lingarr.Contracts.Translation;
using Lingarr.Core.Configuration;
using Lingarr.Core.Data;
using Lingarr.Core.Entities;
using Lingarr.Core.Enum;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Interfaces.Services.Translation;
using Lingarr.Server.Models;
using Lingarr.Server.Models.Batch.Response;
using Lingarr.Server.Models.FileSystem;
using Lingarr.Server.Services.Subtitle;
using Microsoft.EntityFrameworkCore;

namespace Lingarr.Server.Services;

public class ContentTranslationService : IContentTranslationService
{
    private readonly LingarrDbContext _dbContext;
    private readonly ITranslationServiceFactory _translationServiceFactory;
    private readonly ITranslationServiceInstanceService _translationServiceInstanceService;
    private readonly IProgressService _progressService;
    private readonly IStatisticsService _statisticsService;
    private readonly IMediaService _mediaService;
    private readonly ISettingService _settingService;
    private readonly ITranslationRequestEventService _eventService;
    private readonly ITranslationRequestService _translationRequestService;
    private readonly IAsyncTranslationJobRegistry _asyncTranslationJobs;
    private readonly ILogger<ContentTranslationService> _logger;

    public ContentTranslationService(
        LingarrDbContext dbContext,
        ITranslationServiceFactory translationServiceFactory,
        ITranslationServiceInstanceService translationServiceInstanceService,
        IProgressService progressService,
        IStatisticsService statisticsService,
        IMediaService mediaService,
        ISettingService settingService,
        ITranslationRequestEventService eventService,
        ITranslationRequestService translationRequestService,
        IAsyncTranslationJobRegistry asyncTranslationJobs,
        ILogger<ContentTranslationService> logger)
    {
        _dbContext = dbContext;
        _translationServiceFactory = translationServiceFactory;
        _translationServiceInstanceService = translationServiceInstanceService;
        _progressService = progressService;
        _statisticsService = statisticsService;
        _mediaService = mediaService;
        _settingService = settingService;
        _eventService = eventService;
        _translationRequestService = translationRequestService;
        _asyncTranslationJobs = asyncTranslationJobs;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<BatchTranslatedLine[]?> TranslateContentAsync(
        TranslateAbleSubtitleContent translateAbleContent)
    {
        // Resolve internal media id from the client's ArrMediaId
        var mediaId = await GetMediaId(translateAbleContent.ArrMediaId, translateAbleContent.MediaType);

        // Derive canonical title from the media lookup (FormatMediaTitle queries the DB for
        // the resolved movie/episode title). The client's Title becomes an optional override.
        var canonicalTitle = await _translationRequestService.FormatMediaTitle(mediaId, translateAbleContent.MediaType);
        var contentTitle = !string.IsNullOrWhiteSpace(translateAbleContent.Title?.Trim())
            ? translateAbleContent.Title.Trim()
            : canonicalTitle;

        var translationRequest = new TranslationRequest
        {
            MediaId = mediaId,
            Title = contentTitle,
            SourceLanguage = translateAbleContent.SourceLanguage,
            TargetLanguage = translateAbleContent.TargetLanguage,
            SubtitleToTranslate = translateAbleContent.SourceSubtitlePath,
            TranslatedSubtitle = translateAbleContent.TranslatedSubtitlePath,
            MediaType = translateAbleContent.MediaType,
            Status = TranslationStatus.InProgress,
            JobType = TranslationJobType.Translation
        };

        var cancellationTokenSource = new CancellationTokenSource();
        var cancellationToken = cancellationTokenSource.Token;

        try
        {
            BatchTranslatedLine[]? results;
            // Get Translation Settings
            var settings = await _settingService.GetSettings([
                SettingKeys.Translation.UseBatchTranslation,
                SettingKeys.Translation.MaxBatchSize,
                SettingKeys.Translation.StripSubtitleFormatting,
                SettingKeys.Translation.PreserveLineBreaks,
                SettingKeys.Translation.AiContextBefore,
                SettingKeys.Translation.AiContextAfter,
                SettingKeys.Translation.AiContextUseTranslated
            ]);
            var preserveLineBreaks = settings[SettingKeys.Translation.PreserveLineBreaks] == "true";
            var stripSubtitleFormatting = settings[SettingKeys.Translation.StripSubtitleFormatting] == "true";
            var instances = await _translationServiceInstanceService.GetInstances();
            var services = _translationServiceFactory.CreateTranslationServices(instances);
            if (services.Count == 0)
            {
                throw new TranslationException(
                    $"No usable translation services configured: [{string.Join(", ", instances.Select(instance => instance.Name))}]");
            }
            var serviceType = instances[0].Provider;
            var translationService = services[0].Service;

            var matchingRequests = _dbContext.TranslationRequests
                .Where(r => r.MediaId == translationRequest.MediaId
                         && r.MediaType == translationRequest.MediaType
                         && r.Title == translationRequest.Title
                         && r.SourceLanguage == translationRequest.SourceLanguage
                         && r.TargetLanguage == translationRequest.TargetLanguage);

            // Skip if an active content-translation row for this media+target already exists.
            var existingId = await matchingRequests
                .Where(r => r.Status == TranslationStatus.Pending || r.Status == TranslationStatus.InProgress)
                .Select(r => (int?)r.Id)
                .FirstOrDefaultAsync(cancellationToken);

            if (existingId != null)
            {
                _logger.LogInformation(
                    "Duplicate content-translation request skipped for mediaId {MediaId} ({MediaType}) '{Title}' {Src}->{Tgt} (existing id {Id}).",
                    translationRequest.MediaId, translationRequest.MediaType,
                    translationRequest.Title,
                    translationRequest.SourceLanguage, translationRequest.TargetLanguage, existingId.Value);
                return null;
            }

            var latestRequest = await matchingRequests
                .OrderByDescending(r => r.CreatedAt)
                .ThenByDescending(r => r.Id)
                .Select(r => new { r.Id, r.Status })
                .FirstOrDefaultAsync(cancellationToken);

            if (latestRequest?.Status == TranslationStatus.Completed)
            {
                var storedLines = await _dbContext.TranslationRequestLines
                    .AsNoTracking()
                    .Where(line => line.TranslationRequestId == latestRequest.Id)
                    .OrderBy(line => line.Position)
                    .ToListAsync(cancellationToken);

                if (storedLines.DistinctBy(line => line.Position).Count() == storedLines.Count
                    && storedLines.Select(line => (line.Position, line.Source))
                    .SequenceEqual(translateAbleContent.Lines.OrderBy(line => line.Position)
                        .Select(line => (line.Position, line.Line))))
                {
                    _logger.LogInformation(
                        "Completed content-translation request reused for mediaId {MediaId} ({MediaType}) '{Title}' {Src}->{Tgt} (existing id {Id}).",
                        translationRequest.MediaId, translationRequest.MediaType,
                        translationRequest.Title,
                        translationRequest.SourceLanguage, translationRequest.TargetLanguage, latestRequest.Id);
                    var targets = storedLines.ToDictionary(line => line.Position, line => line.Target);
                    return translateAbleContent.Lines.Select(line => new BatchTranslatedLine
                    {
                        Position = line.Position,
                        Line = stripSubtitleFormatting
                            ? SubtitleFormatterService.RemoveMarkup(targets[line.Position])
                            : targets[line.Position]
                    }).ToArray();
                }
            }

            // Add TranslationRequest
            _dbContext.TranslationRequests.Add(translationRequest);
            await _dbContext.SaveChangesAsync(cancellationToken);
            await _eventService.LogEvent(translationRequest.Id, TranslationStatus.InProgress);
            await _translationRequestService.UpdateActiveCount();

            // Add translation as a async translation request with cancellation source
            _asyncTranslationJobs.TryAdd(translationRequest.Id, cancellationTokenSource);


            var subtitleItems = translateAbleContent.Lines.Select(item => new SubtitleItem
            {
                Position = item.Position,
                Lines = new List<string> { item.Line },
                PlaintextLines = new List<string> { item.Line }
            }).ToList();

            // Process Translation
            if (settings[SettingKeys.Translation.UseBatchTranslation] == "true"
                && translateAbleContent.Lines.Count > 1
                && services.Any(e => e.Service is IBatchTranslationService))
            {
                _logger.LogInformation("Processing batch translation request with {lineCount} lines from {sourceLanguage} to {targetLanguage}",
                    translateAbleContent.Lines.Count, translateAbleContent.SourceLanguage, translateAbleContent.TargetLanguage);

                var subtitleTranslator = new SubtitleTranslationService(services, _logger, _progressService);
                var totalSize = translateAbleContent.Lines.Count;
                var maxSize = int.TryParse(settings[SettingKeys.Translation.MaxBatchSize], out var batchSize)
                    ? batchSize
                    : 10000;

                _logger.LogDebug("Batch translation configuration: maxSize={maxSize}, stripFormatting={stripFormatting}, totalLines={totalLines}",
                    maxSize, stripSubtitleFormatting, totalSize);

                await subtitleTranslator.TranslateSubtitlesBatch(
                    subtitleItems,
                    translationRequest,
                    stripSubtitleFormatting,
                    preserveLineBreaks,
                    maxSize,
                    cancellationToken);

                results = subtitleItems.Select(subtitle => new BatchTranslatedLine
                {
                    Position = subtitle.Position,
                    Line = string.Join(" ", subtitle.TranslatedLines)
                }).ToArray();

                _logger.LogInformation("Batch translation completed successfully. Processed {resultCount} translated lines", results.Length);

                await HandleAsyncTranslationCompletion(translationRequest, serviceType, translationService, results, cancellationToken);
                return results;
            }
            else
            {
                var contextBefore = int.TryParse(settings[SettingKeys.Translation.AiContextBefore], out var linesBefore)
                    ? linesBefore
                    : 0;
                var contextAfter = int.TryParse(settings[SettingKeys.Translation.AiContextAfter], out var linesAfter)
                    ? linesAfter
                    : 0;
                var useTranslatedContext = settings[SettingKeys.Translation.AiContextUseTranslated] == "true";

                _logger.LogInformation(
                    "Using individual line translation for {lineCount} lines from {sourceLanguage} to {targetLanguage} (context before: {contextBefore}, after: {contextAfter}, translated context: {useTranslatedContext})",
                    translateAbleContent.Lines.Count,
                    translateAbleContent.SourceLanguage,
                    translateAbleContent.TargetLanguage,
                    contextBefore,
                    contextAfter,
                    useTranslatedContext);

                // Content lines carry no timing information, so nothing can be stacked: opt out of the
                // merge that collapses same-timed .ass layers, otherwise every repeated line would be reused.
                var subtitleTranslator = new SubtitleTranslationService(
                    services, _logger, _progressService, useTranslatedContext, mergeStackedLines: false);

                await subtitleTranslator.TranslateSubtitles(
                    subtitleItems,
                    translationRequest,
                    stripSubtitleFormatting,
                    preserveLineBreaks,
                    contextBefore,
                    contextAfter,
                    cancellationToken);

                // TranslateSubtitles returns partial results when cancellation lands between two lines.
                // Surface it here so the request is marked Cancelled and nothing partial reaches statistics.
                cancellationToken.ThrowIfCancellationRequested();

                results = subtitleItems.Select(subtitle =>
                {
                    var translatedText = string.Join(" ", subtitle.TranslatedLines);
                    return new BatchTranslatedLine
                    {
                        Position = subtitle.Position,
                        Line = stripSubtitleFormatting
                            ? SubtitleFormatterService.RemoveMarkup(translatedText)
                            : translatedText
                    };
                }).ToArray();

                _logger.LogInformation("Individual line translation completed. Processed {resultCount} lines", results.Length);

                await HandleAsyncTranslationCompletion(translationRequest, serviceType, translationService, results, cancellationToken);
                return results;
            }
        }
        catch (OperationCanceledException ex)
        {
            // ExecuteUpdateAsync bypasses change-tracking so a concurrent write cannot abort this save.
            var now = DateTimeOffset.UtcNow;
            await _dbContext.TranslationRequests
                .Where(r => r.Id == translationRequest.Id)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(r => r.Status, TranslationStatus.Cancelled)
                    .SetProperty(r => r.ErrorMessage, ex.Message)
                    .SetProperty(r => r.CompletedAt, now)
                    .SetProperty(r => r.UpdatedAt, now));
            translationRequest.CompletedAt = now;
            translationRequest.Status = TranslationStatus.Cancelled;
            translationRequest.ErrorMessage = ex.Message;
            await _eventService.LogEvent(translationRequest.Id, TranslationStatus.Cancelled, ex.Message);
            await _translationRequestService.UpdateActiveCount();
            await _progressService.Emit(translationRequest, 0);
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error translating subtitle content");
            var now = DateTimeOffset.UtcNow;
            await _dbContext.TranslationRequests
                .Where(r => r.Id == translationRequest.Id)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(r => r.Status, TranslationStatus.Failed)
                    .SetProperty(r => r.ErrorMessage, ex.Message)
                    .SetProperty(r => r.StackTrace, ex.ToString())
                    .SetProperty(r => r.CompletedAt, now)
                    .SetProperty(r => r.UpdatedAt, now));
            translationRequest.CompletedAt = now;
            translationRequest.Status = TranslationStatus.Failed;
            translationRequest.ErrorMessage = ex.Message;
            translationRequest.StackTrace = ex.ToString();
            await _eventService.LogEvent(translationRequest.Id, TranslationStatus.Failed, ex.Message);
            await _translationRequestService.UpdateActiveCount();
            await _progressService.Emit(translationRequest, 0);
            throw;
        }
        finally
        {
            // Remove async translation from async translation jobs
            _asyncTranslationJobs.Remove(translationRequest.Id);
        }
    }

    /// <summary>
    /// Get the Lingarr's media id for the Episode or the Show
    /// </summary>
    private async Task<int> GetMediaId(int arrMediaId, MediaType mediaType)
    {
        switch (mediaType)
        {
            case MediaType.Episode:
                return await _mediaService.GetEpisodeIdOrSyncFromSonarrEpisodeId(arrMediaId);
            case MediaType.Movie:
                return await _mediaService.GetMovieIdOrSyncFromRadarrMovieId(arrMediaId);
            default:
                _logger.LogWarning("Unsupported media type: {MediaType} for translate content async", mediaType);
                return 0;
        }
    }

    /// <summary>
    /// Handles a successful async translation job
    /// </summary>
    private async Task HandleAsyncTranslationCompletion(
        TranslationRequest translationRequest,
        string serviceType,
        ITranslationService translationService,
        BatchTranslatedLine[] results,
        CancellationToken cancellationToken)
    {
        await _statisticsService.UpdateTranslationStatisticsFromLines(translationRequest, serviceType, translationService.ModelName, results);

        var now = DateTimeOffset.UtcNow;
        await _dbContext.TranslationRequests
            .Where(r => r.Id == translationRequest.Id)
            .ExecuteUpdateAsync(s => s
                .SetProperty(r => r.Status, TranslationStatus.Completed)
                .SetProperty(r => r.CompletedAt, now)
                .SetProperty(r => r.UpdatedAt, now), cancellationToken);
        translationRequest.CompletedAt = now;
        translationRequest.Status = TranslationStatus.Completed;
        await _eventService.LogEvent(translationRequest.Id, TranslationStatus.Completed);
        await _translationRequestService.UpdateActiveCount();
        await _progressService.Emit(translationRequest, 100); // Tells the frontend to update translation request to a finished state
    }
}
