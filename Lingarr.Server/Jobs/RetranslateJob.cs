using Hangfire;
using Lingarr.Contracts.Exceptions;
using Lingarr.Contracts.Translation;
using Lingarr.Core.Configuration;
using Lingarr.Core.Data;
using Lingarr.Core.Entities;
using Lingarr.Core.Enum;
using Lingarr.Server.Filters;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Interfaces.Services.Translation;
using Lingarr.Server.Models.FileSystem;
using Lingarr.Server.Services;
using Lingarr.Server.Services.Subtitle;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Extensions;

namespace Lingarr.Server.Jobs;

public class RetranslateJob
{
    private const int MinContextLines = 3;

    private readonly ILogger<RetranslateJob> _logger;
    private readonly ISettingService _settings;
    private readonly LingarrDbContext _dbContext;
    private readonly IProgressService _progressService;
    private readonly ISubtitleService _subtitleService;
    private readonly IScheduleService _scheduleService;
    private readonly ITranslationServiceFactory _translationServiceFactory;
    private readonly ITranslationServiceInstanceService _translationServiceInstanceService;
    private readonly ITranslationRequestService _translationRequestService;
    private readonly IProofreadRequestService _proofreadRequestService;
    private readonly ITranslationRequestEventService _eventService;

    public RetranslateJob(
        ILogger<RetranslateJob> logger,
        ISettingService settings,
        LingarrDbContext dbContext,
        IProgressService progressService,
        ISubtitleService subtitleService,
        IScheduleService scheduleService,
        ITranslationServiceFactory translationServiceFactory,
        ITranslationServiceInstanceService translationServiceInstanceService,
        ITranslationRequestService translationRequestService,
        IProofreadRequestService proofreadRequestService,
        ITranslationRequestEventService eventService)
    {
        _logger = logger;
        _settings = settings;
        _dbContext = dbContext;
        _progressService = progressService;
        _subtitleService = subtitleService;
        _scheduleService = scheduleService;
        _translationServiceFactory = translationServiceFactory;
        _translationServiceInstanceService = translationServiceInstanceService;
        _translationRequestService = translationRequestService;
        _proofreadRequestService = proofreadRequestService;
        _eventService = eventService;
    }

    [AutomaticRetry(Attempts = 0)]
    [Queue("translation")]
    public async Task Execute(
        int translationRequestId,
        List<int> positions,
        bool queueProofread,
        CancellationToken cancellationToken)
    {
        string jobName = JobContextFilter.GetCurrentJobTypeName();
        string jobId = JobContextFilter.GetCurrentJobId();
        TranslationRequest? request = await _dbContext.TranslationRequests.FirstOrDefaultAsync(
            candidate => candidate.Id == translationRequestId, CancellationToken.None);
        if (request == null || request.Status == TranslationStatus.Cancelled)
        {
            return;
        }

        try
        {
            await _scheduleService.UpdateJobState(jobName, JobStatus.Processing.GetDisplayName());
            cancellationToken.ThrowIfCancellationRequested();

            request = await _translationRequestService.UpdateTranslationRequest(
                request, TranslationStatus.InProgress, jobId);
            await _eventService.LogEvent(
                request.Id, TranslationStatus.InProgress, $"Re-translating {positions.Count} lines");
            await _translationRequestService.UpdateActiveCount();
            await _progressService.Emit(request, 0);

            Dictionary<string, string> settings = await _settings.GetSettings([
                SettingKeys.Translation.StripSubtitleFormatting,
                SettingKeys.Translation.PreserveLineBreaks,
                SettingKeys.Translation.AiContextBefore,
                SettingKeys.Translation.AiContextAfter,
                SettingKeys.Translation.AiContextUseTranslated,
                SettingKeys.Translation.UseBatchTranslation,
                SettingKeys.Translation.MaxBatchSize
            ]);
            bool stripSubtitleFormatting = settings[SettingKeys.Translation.StripSubtitleFormatting] == "true";
            bool preserveLineBreaks = settings[SettingKeys.Translation.PreserveLineBreaks] == "true";
            bool useTranslatedContext = settings[SettingKeys.Translation.AiContextUseTranslated] == "true";
            int contextBefore = Math.Max(ParseInt(settings[SettingKeys.Translation.AiContextBefore], 0), MinContextLines);
            int contextAfter = Math.Max(ParseInt(settings[SettingKeys.Translation.AiContextAfter], 0), MinContextLines);

            var instances = await _translationServiceInstanceService.GetInstances();
            var services = _translationServiceFactory.CreateTranslationServices(instances);
            if (services.Count == 0)
            {
                throw new TranslationException(
                    $"No usable translation services configured: [{string.Join(", ", instances.Select(instance => instance.Name))}]");
            }

            bool useBatch = settings[SettingKeys.Translation.UseBatchTranslation] == "true"
                            && services.Any(entry => entry.Service is IBatchTranslationService);
            List<SubtitleItem> sourceSubtitles = await _subtitleService.ReadSubtitles(request.SubtitleToTranslate);
            List<SubtitleItem> translatedSubtitles = await _subtitleService.ReadSubtitles(request.TranslatedSubtitle!);
            Dictionary<int, SubtitleItem> translatedByPosition = translatedSubtitles
                .GroupBy(subtitle => subtitle.Position)
                .ToDictionary(group => group.Key, group => group.First());

            HashSet<int> selected = positions
                .Where(position => translatedByPosition.ContainsKey(position)
                                   && sourceSubtitles.Any(subtitle => subtitle.Position == position))
                .ToHashSet();
            if (selected.Count == 0)
            {
                throw new TranslationException("None of the selected lines exist in the subtitle files");
            }

            List<SubtitleItem> work = BuildWorkList(
                sourceSubtitles,
                translatedByPosition,
                selected,
                useBatch ? 0 : Math.Max(contextBefore, contextAfter));
            SubtitleTranslationService translator = new(services, _logger, _progressService, useTranslatedContext);
            if (useBatch)
            {
                int maxBatchSize = ParseInt(settings[SettingKeys.Translation.MaxBatchSize], 10000);
                await translator.TranslateSubtitlesBatch(
                    work, request, stripSubtitleFormatting, preserveLineBreaks, maxBatchSize, cancellationToken);
            }
            else
            {
                await translator.TranslateSubtitles(
                    work, request, stripSubtitleFormatting, preserveLineBreaks,
                    contextBefore, contextAfter, cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();
            Dictionary<int, List<string>> results = work
                .Where(subtitle => selected.Contains(subtitle.Position))
                .ToDictionary(subtitle => subtitle.Position, subtitle => subtitle.TranslatedLines);
            await WriteTranslatedFile(request.TranslatedSubtitle!, results, stripSubtitleFormatting);
            await RemoveSupersededLines(request.Id, selected);
            await HandleCompletion(jobName, request, selected.Count);
            await QueueProofread(request, queueProofread);
        }
        catch (OperationCanceledException)
        {
            await Restore(request, jobName, TranslationStatus.Cancelled, "Re-translate was cancelled", null);
        }
        catch (Exception exception)
        {
            await Restore(request, jobName, TranslationStatus.Failed, exception.Message, exception);
            throw;
        }
    }

    private static List<SubtitleItem> BuildWorkList(
        List<SubtitleItem> sourceSubtitles,
        Dictionary<int, SubtitleItem> translatedByPosition,
        HashSet<int> selected,
        int neighbours)
    {
        HashSet<int> included = [];
        for (int index = 0; index < sourceSubtitles.Count; index++)
        {
            if (!selected.Contains(sourceSubtitles[index].Position))
            {
                continue;
            }

            for (int near = Math.Max(0, index - neighbours);
                 near <= Math.Min(sourceSubtitles.Count - 1, index + neighbours);
                 near++)
            {
                included.Add(near);
            }
        }

        List<SubtitleItem> work = [];
        for (int index = 0; index < sourceSubtitles.Count; index++)
        {
            SubtitleItem subtitle = sourceSubtitles[index];
            if (!included.Contains(index))
            {
                continue;
            }

            if (selected.Contains(subtitle.Position))
            {
                subtitle.TranslatedLines = [];
                work.Add(subtitle);
            }
            else if (translatedByPosition.TryGetValue(subtitle.Position, out SubtitleItem? translated))
            {
                subtitle.TranslatedLines = translated.Lines;
                work.Add(subtitle);
            }
        }

        return work;
    }

    private async Task WriteTranslatedFile(
        string path,
        Dictionary<int, List<string>> results,
        bool stripSubtitleFormatting)
    {
        using IDisposable fileLock = await SubtitleFileLock.Acquire(path);
        List<SubtitleItem> subtitles = await _subtitleService.ReadSubtitles(path);
        foreach (SubtitleItem subtitle in subtitles)
        {
            subtitle.TranslatedLines = results.TryGetValue(subtitle.Position, out List<string>? lines)
                ? lines
                : subtitle.Lines;
        }

        await _subtitleService.WriteSubtitles(path, subtitles, stripSubtitleFormatting);
    }

    private async Task RemoveSupersededLines(int requestId, HashSet<int> selected)
    {
        List<int> positions = selected.ToList();
        List<int> latestIds = (await _dbContext.TranslationRequestLines
                .Where(line => line.TranslationRequestId == requestId && positions.Contains(line.Position))
                .Select(line => new { line.Id, line.Position })
                .ToListAsync())
            .GroupBy(line => line.Position)
            .Select(group => group.Max(line => line.Id))
            .ToList();
        await _dbContext.TranslationRequestLines
            .Where(line => line.TranslationRequestId == requestId
                           && positions.Contains(line.Position)
                           && !latestIds.Contains(line.Id))
            .ExecuteDeleteAsync();
    }

    private async Task HandleCompletion(string jobName, TranslationRequest request, int lineCount)
    {
        request.CompletedAt = DateTimeOffset.UtcNow;
        request.Status = TranslationStatus.Completed;
        await _dbContext.SaveChangesAsync();
        await _eventService.LogEvent(request.Id, TranslationStatus.Completed, $"Re-translated {lineCount} lines");
        await _translationRequestService.UpdateActiveCount();
        await _progressService.Emit(request, 100);
        await _scheduleService.UpdateJobState(jobName, JobStatus.Succeeded.GetDisplayName());
    }

    private async Task QueueProofread(TranslationRequest request, bool queueProofread)
    {
        if (!queueProofread)
        {
            return;
        }

        try
        {
            await _proofreadRequestService.ProofreadTranslationRequest(request);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Could not queue proofread for translation request {RequestId}", request.Id);
        }
    }

    private async Task Restore(
        TranslationRequest request,
        string jobName,
        TranslationStatus eventStatus,
        string message,
        Exception? exception)
    {
        request.Status = TranslationStatus.Completed;
        request.ErrorMessage = exception == null ? null : message;
        request.StackTrace = exception?.ToString();
        await _dbContext.SaveChangesAsync();
        await _eventService.LogEvent(request.Id, eventStatus, message);
        await _translationRequestService.UpdateActiveCount();
        await _progressService.Emit(request, 100);
        await _scheduleService.UpdateJobState(
            jobName,
            exception == null ? JobStatus.Cancelled.GetDisplayName() : JobStatus.Failed.GetDisplayName());
    }

    private static int ParseInt(string? value, int fallback)
    {
        return int.TryParse(value, out int parsed) ? parsed : fallback;
    }
}
