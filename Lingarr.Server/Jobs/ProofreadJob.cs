using Lingarr.Server.Services.Subtitle;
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
using Lingarr.Server.Models;
using Lingarr.Server.Models.FileSystem;
using Lingarr.Server.Services.Proofread;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Extensions;

namespace Lingarr.Server.Jobs;

public class ProofreadJob
{
    private readonly ILogger<ProofreadJob> _logger;
    private readonly ISettingService _settings;
    private readonly ITranslationOptionsProvider _translationOptionsProvider;
    private readonly LingarrDbContext _dbContext;
    private readonly IProgressService _progressService;
    private readonly ISubtitleService _subtitleService;
    private readonly IScheduleService _scheduleService;
    private readonly ITranslationServiceFactory _translationServiceFactory;
    private readonly ITranslationServiceInstanceService _translationServiceInstanceService;
    private readonly ITranslationRequestService _translationRequestService;
    private readonly ITranslationRequestEventService _eventService;

    public ProofreadJob(
        ILogger<ProofreadJob> logger,
        ISettingService settings,
        ITranslationOptionsProvider translationOptionsProvider,
        LingarrDbContext dbContext,
        IProgressService progressService,
        ISubtitleService subtitleService,
        IScheduleService scheduleService,
        ITranslationServiceFactory translationServiceFactory,
        ITranslationServiceInstanceService translationServiceInstanceService,
        ITranslationRequestService translationRequestService,
        ITranslationRequestEventService eventService)
    {
        _logger = logger;
        _settings = settings;
        _translationOptionsProvider = translationOptionsProvider;
        _dbContext = dbContext;
        _progressService = progressService;
        _subtitleService = subtitleService;
        _scheduleService = scheduleService;
        _translationServiceFactory = translationServiceFactory;
        _translationServiceInstanceService = translationServiceInstanceService;
        _translationRequestService = translationRequestService;
        _eventService = eventService;
    }

    [AutomaticRetry(Attempts = 0)]
    [TranslationQueue]
    public async Task Execute(
        TranslationRequest translationRequest,
        CancellationToken cancellationToken)
    {
        var jobName = JobContextFilter.GetCurrentJobTypeName();
        var jobId = JobContextFilter.GetCurrentJobId();

        try
        {
            await _scheduleService.UpdateJobState(jobName, JobStatus.Processing.GetDisplayName());
            cancellationToken.ThrowIfCancellationRequested();

            var request = await _translationRequestService.UpdateTranslationRequest(translationRequest,
                TranslationStatus.InProgress,
                jobId);
            await _eventService.LogEvent(request.Id, TranslationStatus.InProgress, "Proofread started");
            await ResetProofreadScore(request, cancellationToken);
            await _translationRequestService.UpdateActiveCount();
            await _progressService.Emit(request, 0);

            if (string.IsNullOrEmpty(request.TranslatedSubtitle))
            {
                throw new TranslationException(
                    $"Translation request {request.Id} has no translated subtitle to proofread.");
            }

            Dictionary<string, string> settings = await _settings.GetSettings([
                SettingKeys.Translation.ProofreadMode,
                SettingKeys.Translation.ProofreadDictionaryPath,
                SettingKeys.Translation.ProofreadAllowedWords
            ]);
            bool stripSubtitleFormatting = (await _translationOptionsProvider.GetOptions()).StripSubtitleFormatting;
            bool useDictionary = Enum.TryParse(settings.GetValueOrDefault(SettingKeys.Translation.ProofreadMode),
                                     true, out ProofreadMode mode)
                                 && mode == ProofreadMode.Dictionary;
            var instances = await _translationServiceInstanceService.GetInstances();
            var services = _translationServiceFactory.CreateTranslationServices(instances);

            _logger.LogInformation("ProofreadJob started for subtitle: |Green|{filePath}|/Green|",
                request.TranslatedSubtitle);

            using IDisposable fileLock = await SubtitleFileLock.Acquire(request.TranslatedSubtitle, cancellationToken);
            var sourceSubtitles = await _subtitleService.ReadSubtitles(request.SubtitleToTranslate);
            var translatedSubtitles = await _subtitleService.ReadSubtitles(request.TranslatedSubtitle);
            var sourceByPosition = sourceSubtitles
                .GroupBy(subtitle => subtitle.Position)
                .ToDictionary(group => group.Key, group => group.First());

            foreach (SubtitleItem subtitle in translatedSubtitles)
            {
                subtitle.TranslatedLines = subtitle.Lines;
            }

            (int revised, int checkedLines) = useDictionary
                ? await ProofreadWithDictionary(request, services, instances, translatedSubtitles, sourceByPosition,
                    stripSubtitleFormatting, settings, cancellationToken)
                : await ProofreadLineByLine(request, services, instances, translatedSubtitles, sourceByPosition,
                    stripSubtitleFormatting, cancellationToken);

            await _subtitleService.WriteSubtitles(
                request.TranslatedSubtitle,
                translatedSubtitles,
                stripSubtitleFormatting);

            _logger.LogInformation("ProofreadJob completed and rewrote subtitle: |Green|{filePath}|/Green|",
                request.TranslatedSubtitle);

            await HandleCompletion(jobName, request, revised, checkedLines, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            await HandleCancellation(jobName, translationRequest);
        }
        catch (Exception ex)
        {
            translationRequest = await _translationRequestService.FailTranslationRequest(translationRequest, ex, jobId);
            translationRequest.Status = TranslationStatus.Completed;
            await _dbContext.SaveChangesAsync();
            await _scheduleService.UpdateJobState(jobName, JobStatus.Failed.GetDisplayName());
            await _translationRequestService.UpdateActiveCount();
            await _progressService.Emit(translationRequest, 100);
            throw;
        }
    }

    private async Task<(int Revised, int Checked)> ProofreadLineByLine(
        TranslationRequest request,
        IReadOnlyList<TranslationServiceEntry> services,
        List<TranslationServiceInstance> instances,
        List<SubtitleItem> translatedSubtitles,
        Dictionary<int, SubtitleItem> sourceByPosition,
        bool stripSubtitleFormatting,
        CancellationToken cancellationToken)
    {
        var proofreadEntry = services.FirstOrDefault(entry => entry.Service is IProofreadService);
        if (proofreadEntry.Service is not IProofreadService proofreadService)
        {
            throw new TranslationException(
                $"No configured translation service supports proofreading: [{string.Join(", ", instances.Select(instance => instance.Name))}]");
        }

        var revised = 0;
        var checkedLines = 0;
        var total = translatedSubtitles.Count;
        var iteration = 0;
        var lastProgress = -1;

        foreach (var subtitle in translatedSubtitles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            iteration++;

            if (sourceByPosition.TryGetValue(subtitle.Position, out var sourceSubtitle))
            {
                var sourceText = string.Join(" ", ContentLines(sourceSubtitle, stripSubtitleFormatting));
                var translatedText = string.Join(" ", ContentLines(subtitle, stripSubtitleFormatting));

                if (!string.IsNullOrWhiteSpace(sourceText) && !string.IsNullOrWhiteSpace(translatedText))
                {
                    checkedLines++;
                    var proofread = await proofreadService.ProofreadAsync(
                        sourceText,
                        translatedText,
                        request.SourceLanguage,
                        request.TargetLanguage,
                        cancellationToken);

                    if (!string.IsNullOrWhiteSpace(proofread)
                        && !string.Equals(proofread.Trim(), translatedText.Trim(), StringComparison.Ordinal))
                    {
                        subtitle.TranslatedLines = [proofread];
                        revised++;

                        await _progressService.EmitProofreadLine(
                            request,
                            subtitle.Position,
                            sourceText,
                            proofread,
                            proofreadEntry.Name,
                            fromProofreadJob: true);
                    }
                }
            }

            var progress = (int)Math.Round((double)iteration * 100 / total);
            if (progress != lastProgress)
            {
                await _progressService.Emit(request, progress, iteration, total);
                lastProgress = progress;
            }
        }

        return (revised, checkedLines);
    }

    private async Task<(int Revised, int Checked)> ProofreadWithDictionary(
        TranslationRequest request,
        IReadOnlyList<TranslationServiceEntry> services,
        List<TranslationServiceInstance> instances,
        List<SubtitleItem> translatedSubtitles,
        Dictionary<int, SubtitleItem> sourceByPosition,
        bool stripSubtitleFormatting,
        Dictionary<string, string> settings,
        CancellationToken cancellationToken)
    {
        TranslationServiceEntry completionEntry =
            services.FirstOrDefault(entry => entry.Service is IStructuredCompletionService);
        if (completionEntry.Service is not IStructuredCompletionService completionService)
        {
            throw new TranslationException(
                $"No configured translation service supports dictionary proofreading: [{string.Join(", ", instances.Select(instance => instance.Name))}]");
        }

        SpellChecker spellChecker = SpellChecker.Load(
            settings.GetValueOrDefault(SettingKeys.Translation.ProofreadDictionaryPath) ?? string.Empty,
            request.TargetLanguage,
            settings.GetValueOrDefault(SettingKeys.Translation.ProofreadAllowedWords) ?? string.Empty);

        List<SubtitleItem> paired = translatedSubtitles
            .Where(subtitle => sourceByPosition.ContainsKey(subtitle.Position))
            .ToList();
        List<string> source = paired
            .Select(subtitle => string.Join("\n", ContentLines(sourceByPosition[subtitle.Position], stripSubtitleFormatting)))
            .ToList();
        List<string> original = paired
            .Select(subtitle => string.Join("\n", ContentLines(subtitle, stripSubtitleFormatting)))
            .ToList();
        List<string> translated = original.ToList();

        DictionaryProofreader proofreader = new(spellChecker, completionService);
        DictionaryProofreadResult result = await proofreader.Proofread(
            translated,
            source,
            request.SourceLanguage,
            request.TargetLanguage,
            cancellationToken,
            progress => _progressService.Emit(request, progress));

        int revised = 0;
        for (int index = 0; index < paired.Count; index++)
        {
            if (translated[index] == original[index])
            {
                continue;
            }

            paired[index].TranslatedLines = translated[index].Split('\n').ToList();
            revised++;
            await _progressService.EmitProofreadLine(
                request,
                paired[index].Position,
                source[index],
                translated[index],
                completionEntry.Name,
                fromProofreadJob: true);
        }

        if (result.Remaining.Count > 0)
        {
            string remaining = string.Join("; ", result.Remaining
                .OrderBy(entry => entry.Key)
                .Select(entry => $"{paired[entry.Key].Position}: {string.Join(", ", entry.Value)}"));
            _logger.LogWarning("Dictionary proofread left {Count} flagged lines in {filePath}: {Remaining}",
                result.Remaining.Count, request.TranslatedSubtitle, remaining);
            await _eventService.LogEvent(request.Id, TranslationStatus.InProgress,
                $"Dictionary proofread left {result.Remaining.Count} flagged lines: {remaining}");
        }

        return (revised, result.Flagged);
    }

    private static List<string> ContentLines(SubtitleItem subtitle, bool stripSubtitleFormatting)
    {
        return stripSubtitleFormatting ? subtitle.PlaintextLines : subtitle.Lines;
    }

    private async Task ResetProofreadScore(TranslationRequest translationRequest, CancellationToken cancellationToken)
    {
        translationRequest.ProofreadChangedLines = null;
        translationRequest.ProofreadCheckedLines = null;
        await _dbContext.SaveChangesAsync(cancellationToken);

        await _dbContext.TranslationRequestLines
            .Where(line => line.TranslationRequestId == translationRequest.Id && line.ProofreadChanged)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(line => line.ProofreadChanged, false)
                    .SetProperty(line => line.UpdatedAt, DateTimeOffset.UtcNow),
                cancellationToken);
    }

    private async Task HandleCompletion(
        string jobName,
        TranslationRequest translationRequest,
        int revised,
        int checkedLines,
        CancellationToken cancellationToken)
    {
        translationRequest.CompletedAt = DateTimeOffset.UtcNow;
        translationRequest.Status = TranslationStatus.Completed;
        translationRequest.ProofreadChangedLines = revised;
        translationRequest.ProofreadCheckedLines = checkedLines;
        await _dbContext.SaveChangesAsync(cancellationToken);
        await _eventService.LogEvent(translationRequest.Id, TranslationStatus.Completed,
            $"Proofread completed, {revised} of {checkedLines} lines revised");
        await _translationRequestService.UpdateActiveCount();
        await _progressService.Emit(translationRequest, 100);
        await _scheduleService.UpdateJobState(jobName, JobStatus.Succeeded.GetDisplayName());
    }

    private async Task HandleCancellation(string jobName, TranslationRequest request)
    {
        _logger.LogInformation("Proofread cancelled for subtitle: |Orange|{subtitlePath}|/Orange|",
            request.TranslatedSubtitle);
        var translationRequest =
            await _dbContext.TranslationRequests.FirstOrDefaultAsync(candidate => candidate.Id == request.Id);

        if (translationRequest != null)
        {
            translationRequest.Status = TranslationStatus.Completed;
            translationRequest.ErrorMessage = null;
            await _dbContext.SaveChangesAsync();
            await _eventService.LogEvent(translationRequest.Id, TranslationStatus.Cancelled, "Proofread was cancelled");

            await _translationRequestService.UpdateActiveCount();
            await _progressService.Emit(translationRequest, 100);
            await _scheduleService.UpdateJobState(jobName, JobStatus.Cancelled.GetDisplayName());
        }
    }
}
