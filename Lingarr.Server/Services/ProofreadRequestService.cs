using Lingarr.Contracts.Models;
using Lingarr.Contracts.Translation;
using Lingarr.Core.Data;
using Lingarr.Core.Entities;
using Lingarr.Core.Enum;
using Lingarr.Server.Exceptions;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Interfaces.Services.Translation;
using Lingarr.Server.Jobs;
using Lingarr.Server.Models;
using Lingarr.Server.Services.Subtitle;
using Microsoft.EntityFrameworkCore;

namespace Lingarr.Server.Services;

public class ProofreadRequestService : IProofreadRequestService
{
    private const string ManualService = "manual";
    private readonly LingarrDbContext _dbContext;
    private readonly ITranslationServiceFactory _translationServiceFactory;
    private readonly ITranslationServiceInstanceService _translationServiceInstanceService;
    private readonly IProgressService _progressService;
    private readonly ITranslationOptionsProvider _translationOptionsProvider;
    private readonly ISubtitleService _subtitleService;
    private readonly ITranslationRequestEventService _eventService;
    private readonly ITranslationRequestService _translationRequestService;
    private readonly ILogger<ProofreadRequestService> _logger;

    public ProofreadRequestService(
        LingarrDbContext dbContext,
        ITranslationServiceFactory translationServiceFactory,
        ITranslationServiceInstanceService translationServiceInstanceService,
        IProgressService progressService,
        ITranslationOptionsProvider translationOptionsProvider,
        ISubtitleService subtitleService,
        ITranslationRequestEventService eventService,
        ITranslationRequestService translationRequestService,
        ILogger<ProofreadRequestService> logger)
    {
        _dbContext = dbContext;
        _translationServiceFactory = translationServiceFactory;
        _translationServiceInstanceService = translationServiceInstanceService;
        _progressService = progressService;
        _translationOptionsProvider = translationOptionsProvider;
        _subtitleService = subtitleService;
        _eventService = eventService;
        _translationRequestService = translationRequestService;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<ProofreadStatusResponse> GetProofreadStatus()
    {
        var entry = await ResolveProofreadService();
        return new ProofreadStatusResponse
        {
            Supported = entry != null,
            Service = entry?.Name
        };
    }

    /// <inheritdoc />
    public async Task<string?> ProofreadLine(
        ProofreadLineRequest proofreadLineRequest,
        CancellationToken cancellationToken)
    {
        var entry = await ResolveProofreadService();
        if (entry == null)
        {
            return null;
        }

        return await entry.Value.Service.ProofreadAsync(
            proofreadLineRequest.SourceLine,
            proofreadLineRequest.TranslatedLine,
            proofreadLineRequest.SourceLanguage,
            proofreadLineRequest.TargetLanguage,
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<string?> ProofreadTranslationRequest(TranslationRequest proofreadRequest)
    {
        var translationRequest = await _dbContext.TranslationRequests.FirstOrDefaultAsync(
            candidate => candidate.Id == proofreadRequest.Id);
        if (translationRequest == null)
        {
            return null;
        }

        if (translationRequest.Status != TranslationStatus.Completed)
        {
            _logger.LogInformation(
                "Proofread skipped for request {Id}: status {Status} is not Completed.",
                translationRequest.Id, translationRequest.Status);
            return null;
        }

        if (string.IsNullOrEmpty(translationRequest.TranslatedSubtitle))
        {
            _logger.LogInformation(
                "Proofread skipped for request {Id}: no translated subtitle is recorded.",
                translationRequest.Id);
            return null;
        }

        translationRequest.Status = TranslationStatus.Pending;
        translationRequest.ErrorMessage = null;
        translationRequest.StackTrace = null;
        translationRequest.JobType = TranslationJobType.Proofread;
        translationRequest.IsPriority = false;
        await _dbContext.SaveChangesAsync();
        await _eventService.LogEvent(translationRequest.Id, TranslationStatus.Pending, "Proofread queued");

        var jobId = await _translationRequestService.EnqueueJob<ProofreadJob>(translationRequest, job =>
            job.Execute(translationRequest, CancellationToken.None));
        await _translationRequestService.UpdateActiveCount();

        return $"Translation request with id {proofreadRequest.Id} is being proofread, new job id {jobId}";
    }

    /// <inheritdoc />
    public async Task<string?> ApplyProofreadLine(ProofreadLineApplyRequest applyRequest)
    {
        var translationRequest = await _dbContext.TranslationRequests.FirstOrDefaultAsync(
            candidate => candidate.Id == applyRequest.Id);
        if (translationRequest == null ||
            string.IsNullOrEmpty(translationRequest.TranslatedSubtitle) ||
            string.IsNullOrEmpty(translationRequest.SubtitleToTranslate))
        {
            return null;
        }

        bool stripSubtitleFormatting = (await _translationOptionsProvider.GetOptions()).StripSubtitleFormatting;

        using IDisposable? fileLock = await SubtitleFileLock.TryAcquire(
            translationRequest.TranslatedSubtitle,
            TimeSpan.FromSeconds(2));
        if (fileLock == null)
        {
            throw new SubtitleLockedException(
                "A proofread is running for this subtitle. Try again when it finishes.");
        }

        var translatedSubtitles = await _subtitleService.ReadSubtitles(translationRequest.TranslatedSubtitle);
        var target = translatedSubtitles.FirstOrDefault(subtitle => subtitle.Position == applyRequest.Position);
        if (target == null)
        {
            return null;
        }

        var sourceSubtitles = await _subtitleService.ReadSubtitles(translationRequest.SubtitleToTranslate);
        var sourceSubtitle = sourceSubtitles.FirstOrDefault(subtitle => subtitle.Position == applyRequest.Position);
        var sourceText = sourceSubtitle == null
            ? string.Empty
            : string.Join(" ", stripSubtitleFormatting ? sourceSubtitle.PlaintextLines : sourceSubtitle.Lines);

        foreach (var subtitle in translatedSubtitles)
        {
            subtitle.TranslatedLines = subtitle.Lines;
        }
        target.TranslatedLines = [applyRequest.Target];

        var service = applyRequest.Origin == ProofreadLineOrigin.Manual
            ? ManualService
            : (await ResolveProofreadService())?.Name;

        await _progressService.EmitProofreadLine(
            translationRequest,
            applyRequest.Position,
            sourceText,
            applyRequest.Target,
            service,
            fromProofreadJob: false);

        await _subtitleService.WriteSubtitles(
            translationRequest.TranslatedSubtitle,
            translatedSubtitles,
            stripSubtitleFormatting);

        return $"Line {applyRequest.Position} of translation request with id {applyRequest.Id} has been updated";
    }

    private async Task<(string Name, IProofreadService Service)?> ResolveProofreadService()
    {
        var instances = await _translationServiceInstanceService.GetInstances();
        var services = _translationServiceFactory.CreateTranslationServices(instances);

        foreach (var entry in services)
        {
            if (entry.Service is IProofreadService proofreadService)
            {
                return (entry.Name, proofreadService);
            }
        }

        return null;
    }
}
