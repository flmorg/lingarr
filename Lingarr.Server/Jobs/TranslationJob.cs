using Lingarr.Server.Services.Subtitle;
﻿using Hangfire;
using Lingarr.Contracts.Exceptions;
using Lingarr.Contracts.Translation;
using Lingarr.Core.Configuration;
using Lingarr.Core.Data;
using Lingarr.Core.Entities;
using Lingarr.Core.Enum;
using Lingarr.Server.Filters;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Interfaces.Services.Translation;
using Lingarr.Server.Extensions;
using Lingarr.Server.Models;
using Lingarr.Server.Models.FileSystem;
using Lingarr.Server.Services;
using Lingarr.Server.Services.Translation.Base;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Extensions;
using SubtitleValidationOptions = Lingarr.Server.Models.SubtitleValidationOptions;
using SubtitleValidationResult = Lingarr.Server.Models.SubtitleValidationResult;

namespace Lingarr.Server.Jobs;

public class TranslationJob
{
    private readonly ILogger<TranslationJob> _logger;
    private readonly LingarrDbContext _dbContext;
    private readonly IProgressService _progressService;
    private readonly ISubtitleService _subtitleService;
    private readonly IScheduleService _scheduleService;
    private readonly IStatisticsService _statisticsService;
    private readonly ITranslationServiceFactory _translationServiceFactory;
    private readonly ITranslationServiceInstanceService _translationServiceInstanceService;
    private readonly ITranslationRequestService _translationRequestService;
    private readonly IProofreadRequestService _proofreadRequestService;
    private readonly ITranslationRequestEventService _eventService;
    private readonly ITranslationQueueService _translationQueueService;
    private readonly IRetranslationService _retranslationService;
    private readonly ITranslationOptionsProvider _translationOptionsProvider;

    public TranslationJob(
        ILogger<TranslationJob> logger,
        LingarrDbContext dbContext,
        IProgressService progressService,
        ISubtitleService subtitleService,
        IScheduleService scheduleService,
        IStatisticsService statisticsService,
        ITranslationServiceFactory translationServiceFactory,
        ITranslationServiceInstanceService translationServiceInstanceService,
        ITranslationRequestService translationRequestService,
        IProofreadRequestService proofreadRequestService,
        ITranslationRequestEventService eventService,
        ITranslationQueueService translationQueueService,
        IRetranslationService retranslationService,
        ITranslationOptionsProvider translationOptionsProvider)
    {
        _logger = logger;
        _dbContext = dbContext;
        _progressService = progressService;
        _subtitleService = subtitleService;
        _scheduleService = scheduleService;
        _statisticsService = statisticsService;
        _translationServiceFactory = translationServiceFactory;
        _translationServiceInstanceService = translationServiceInstanceService;
        _translationRequestService = translationRequestService;
        _proofreadRequestService = proofreadRequestService;
        _eventService = eventService;
        _translationQueueService = translationQueueService;
        _retranslationService = retranslationService;
        _translationOptionsProvider = translationOptionsProvider;
    }

    [AutomaticRetry(Attempts = 0)]
    [TranslationQueue]
    public async Task Execute(
        TranslationRequest translationRequest,
        CancellationToken cancellationToken)
    {
        if (await _translationQueueService.IsPaused())
        {
            await _translationQueueService.Defer(translationRequest);
            return;
        }

        var jobName = JobContextFilter.GetCurrentJobTypeName();
        var jobId = JobContextFilter.GetCurrentJobId();

        try
        {
            await _scheduleService.UpdateJobState(jobName, JobStatus.Processing.GetDisplayName());
            cancellationToken.ThrowIfCancellationRequested();

            var storedStatus = await _dbContext.TranslationRequests
                .Where(storedRequest => storedRequest.Id == translationRequest.Id)
                .Select(storedRequest => (TranslationStatus?)storedRequest.Status)
                .FirstOrDefaultAsync(cancellationToken);
            if (storedStatus is null or TranslationStatus.Completed or TranslationStatus.Cancelled)
            {
                _logger.LogInformation(
                    "Skipping translation job for request {RequestId}, it is no longer runnable ({Status}).",
                    translationRequest.Id, storedStatus);
                return;
            }

            var request = await _translationRequestService.UpdateTranslationRequest(translationRequest,
                TranslationStatus.InProgress,
                jobId);
            await _eventService.LogEvent(request.Id, TranslationStatus.InProgress);
            await _translationRequestService.UpdateActiveCount();

            _logger.LogInformation("TranslateJob started for subtitle: |Green|{filePath}|/Green|",
                translationRequest.SubtitleToTranslate);
            TranslationOptions options = await _translationOptionsProvider.GetOptions();
            var instances = await _translationServiceInstanceService.GetInstances();
            bool stripSubtitleFormatting = options.StripSubtitleFormatting;
            bool preserveLineBreaks = options.PreserveLineBreaks;
            bool addTranslatorInfo = options.AddTranslatorInfo;
            bool removeLanguageTag = options.RemoveLanguageTag;
            int contextBefore = options.AiContextBefore;
            int contextAfter = options.AiContextAfter;
            bool useTranslatedContext = options.AiContextUseTranslated;

            // validate subtitles
            if (options.ValidateSubtitles)
            {
                SubtitleValidationResult validation = _subtitleService.ValidateSubtitle(request.SubtitleToTranslate, options.Validation);
                if (!validation.IsValid)
                {
                    throw new TranslationException($"Subtitle is not valid: {validation.Reason}");
                }
            }

            // translate subtitles
            var services = _translationServiceFactory.CreateTranslationServices(instances);
            if (services.Count == 0)
            {
                throw new TranslationException($"No usable translation services configured: [{string.Join(", ", instances.Select(instance => instance.Name))}]");
            }
            MediaPromptContext? mediaPromptContext = await _dbContext.GetMediaPromptContext(
                request.MediaId, request.MediaType, cancellationToken);
            foreach (TranslationServiceEntry entry in services)
            {
                if (entry.Service is BaseLanguageService languageService)
                {
                    languageService.SetMediaPromptContext(mediaPromptContext);
                }
            }
            var translator = new SubtitleTranslationService(services, _logger, _progressService, useTranslatedContext);
            var subtitles = await _subtitleService.ReadSubtitles(request.SubtitleToTranslate);
            if (subtitles.Count == 0)
            {
                throw new TranslationException("Subtitle contains no lines");
            }

            // subtitle already carries a translation from an earlier prior run.
            // Group by Position and keep the most recent row in case the same position was used more than once.
            var persistedLines = (await _dbContext.TranslationRequestLines
                    .Where(line => line.TranslationRequestId == request.Id)
                    .Select(line => new { line.Id, line.Position, line.Target })
                    .ToListAsync(cancellationToken))
                .GroupBy(line => line.Position)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(l => l.Id).First().Target);

            if (persistedLines.Count > 0)
            {
                _logger.LogInformation(
                    "Resuming translation for request {RequestId}: {Resumed} of {Total} lines already translated.",
                    request.Id, persistedLines.Count, subtitles.Count);

                foreach (var subtitle in subtitles)
                {
                    if (persistedLines.TryGetValue(subtitle.Position, out var target))
                    {
                        subtitle.TranslatedLines = target.Split('\n').ToList();
                    }
                }
            }

            List<SubtitleItem> translatedSubtitles;
            if (options.UseBatchTranslation
                && services.Any(entry => entry.Service is IBatchTranslationService))
            {
                int maxSize = options.MaxBatchSize;

                _logger.LogInformation(
                    "Using batch translation with max batch size: {maxBatchSize} for subtitle: {filePath}",
                    maxSize, translationRequest.SubtitleToTranslate);

                translatedSubtitles = await translator.TranslateSubtitlesBatch(
                    subtitles,
                    request,
                    stripSubtitleFormatting,
                    preserveLineBreaks,
                    maxSize,
                    cancellationToken);
            }
            else
            {
                if (contextBefore > 0 || contextAfter > 0)
                {
                    _logger.LogInformation(
                        "Using individual translation with context (before: {contextBefore}, after: {contextAfter}, translated context: {useTranslatedContext}) for subtitle: {filePath}",
                        contextBefore, contextAfter, useTranslatedContext, translationRequest.SubtitleToTranslate);
                }

                translatedSubtitles = await translator.TranslateSubtitles(
                    subtitles,
                    request,
                    stripSubtitleFormatting,
                    preserveLineBreaks,
                    contextBefore,
                    contextAfter,
                    cancellationToken
                );
            }

            if (options.FixOverlappingSubtitles)
            {
                translatedSubtitles = _subtitleService.FixOverlappingSubtitles(translatedSubtitles);
            }

            TranslationServiceEntry usedService = translator.GetMostUsedService();
            string serviceType = usedService.Name;
            ITranslationService translationService = usedService.Service;

            if (addTranslatorInfo)
            {
                _subtitleService.AddTranslatorInfo(serviceType, translatedSubtitles, translationService);
            }

            if (stripSubtitleFormatting)
            {
                var format = translatedSubtitles.FirstOrDefault()?.SsaFormat;
                if (format != null)
                {
                    format.Styles = [];
                }
            }

            // statistics tracking, only count subtitles translated by this run
            var newlyTranslatedSubtitles = persistedLines.Count == 0
                ? translatedSubtitles
                : translatedSubtitles.Where(s => !persistedLines.ContainsKey(s.Position)).ToList();
            await _statisticsService.UpdateTranslationStatisticsFromSubtitles(
                request, serviceType, translationService.ModelName, newlyTranslatedSubtitles);

            string subtitleTag = options.UseSubtitleTagging ? options.SubtitleTag : "";

            string outputPattern = options.SubtitleOutputPattern;

            await WriteSubtitles(request, translatedSubtitles, stripSubtitleFormatting, subtitleTag, removeLanguageTag,
                outputPattern);
            await HandleCompletion(jobName, request, cancellationToken);
            if (!await QueueAutoHeal(request))
            {
                await QueueProofread(request);
            }
        }
        catch (OperationCanceledException)
        {
            await HandleCancellation(jobName, translationRequest);
        }
        catch (Exception ex)
        {
            await _translationRequestService.ClearMediaHash(translationRequest);
            translationRequest = await _translationRequestService.FailTranslationRequest(translationRequest, ex, jobId);
            await _scheduleService.UpdateJobState(jobName, JobStatus.Failed.GetDisplayName());
            await _translationRequestService.UpdateActiveCount();
            await _progressService.Emit(translationRequest, 0);
            throw;
        }
    }

    private async Task WriteSubtitles(TranslationRequest translationRequest,
        List<SubtitleItem> translatedSubtitles,
        bool stripSubtitleFormatting,
        string subtitleTag,
        bool removeLanguageTag,
        string outputPattern)
    {
        try
        {
            var targetLanguage = removeLanguageTag ? "" : translationRequest.TargetLanguage;

            var outputPath = _subtitleService.CreateFilePath(
                translationRequest.SubtitleToTranslate,
                targetLanguage,
                subtitleTag,
                outputPattern);

            using (await SubtitleFileLock.Acquire(outputPath))
            {
                await _subtitleService.WriteSubtitles(outputPath, translatedSubtitles, stripSubtitleFormatting);
            }
            translationRequest.TranslatedSubtitle = outputPath;
            await _dbContext.SaveChangesAsync();

            _logger.LogInformation("TranslateJob completed and created subtitle: |Green|{filePath}|/Green|",
                outputPath);
        }
        catch (Exception e)
        {
            _logger.LogError(e, e.Message);
            throw;
        }
    }

    private async Task HandleCompletion(
        string jobName,
        TranslationRequest translationRequest,
        CancellationToken cancellationToken)
    {
        translationRequest.CompletedAt = DateTimeOffset.UtcNow;
        translationRequest.Status = TranslationStatus.Completed;
        await _dbContext.SaveChangesAsync(cancellationToken);
        await _eventService.LogEvent(translationRequest.Id, TranslationStatus.Completed);
        await _translationRequestService.UpdateActiveCount();
        await _progressService.Emit(translationRequest, 100);
        await _scheduleService.UpdateJobState(jobName, JobStatus.Succeeded.GetDisplayName());
    }

    private async Task<bool> QueueAutoHeal(TranslationRequest translationRequest)
    {
        TranslationOptions options = await _translationOptionsProvider.GetOptions();
        if (!options.AutoHealUntranslatedLines)
        {
            return false;
        }

        try
        {
            return await _retranslationService.QueueUntranslated(translationRequest.Id, options.ProofreadAfterTranslation);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Could not queue re-translate for translation request {RequestId}",
                translationRequest.Id);
            return false;
        }
    }

    private async Task QueueProofread(TranslationRequest translationRequest)
    {
        if (!(await _translationOptionsProvider.GetOptions()).ProofreadAfterTranslation)
        {
            return;
        }

        try
        {
            await _proofreadRequestService.ProofreadTranslationRequest(translationRequest);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Could not queue proofread for translation request {RequestId}",
                translationRequest.Id);
        }
    }

    private async Task HandleCancellation(string jobName, TranslationRequest request)
    {
        _logger.LogInformation("Translation cancelled for subtitle: |Orange|{subtitlePath}|/Orange|",
            request.SubtitleToTranslate);
        var translationRequest =
            await _dbContext.TranslationRequests.FirstOrDefaultAsync(translationRequest =>
                translationRequest.Id == request.Id);

        if (translationRequest != null)
        {
            translationRequest.CompletedAt = DateTimeOffset.UtcNow;
            translationRequest.Status = TranslationStatus.Cancelled;
            translationRequest.ErrorMessage = "Translation was cancelled";
            await _dbContext.SaveChangesAsync();
            await _eventService.LogEvent(translationRequest.Id, TranslationStatus.Cancelled, "Translation was cancelled");

            await _translationRequestService.ClearMediaHash(translationRequest);
            await _translationRequestService.UpdateActiveCount();
            await _progressService.Emit(translationRequest, 0);
            await _scheduleService.UpdateJobState(jobName, JobStatus.Cancelled.GetDisplayName());
        }
    }
}