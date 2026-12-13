using Hangfire;
using Lingarr.Core.Data;
using Lingarr.Core.Entities;
using Lingarr.Core.Enum;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Jobs;
using Microsoft.EntityFrameworkCore;

namespace Lingarr.Server.Services.Retranslation;

public class RetranslationService : IRetranslationService
{
    private readonly ILogger<RetranslationService> _logger;
    private readonly LingarrDbContext _dbContext;
    private readonly IBackgroundJobClient _backgroundJobClient;
    private readonly ITranslationRequestService _translationRequestService;
    private readonly ITranslationRequestEventService _eventService;

    public RetranslationService(
        ILogger<RetranslationService> logger,
        LingarrDbContext dbContext,
        IBackgroundJobClient backgroundJobClient,
        ITranslationRequestService translationRequestService,
        ITranslationRequestEventService eventService)
    {
        _logger = logger;
        _dbContext = dbContext;
        _backgroundJobClient = backgroundJobClient;
        _translationRequestService = translationRequestService;
        _eventService = eventService;
    }

    /// <inheritdoc />
    public async Task<string?> Queue(int id, List<int> positions, bool queueProofread = false)
    {
        TranslationRequest? request = await _dbContext.TranslationRequests.FirstOrDefaultAsync(
            candidate => candidate.Id == id);
        List<int> distinctPositions = positions.Distinct().ToList();
        if (request == null
            || distinctPositions.Count == 0
            || string.IsNullOrEmpty(request.TranslatedSubtitle)
            || string.IsNullOrEmpty(request.SubtitleToTranslate)
            || request.Status is not (TranslationStatus.Completed or TranslationStatus.Failed))
        {
            _logger.LogInformation("Re-translate skipped for request {Id}.", id);
            return null;
        }

        request.Status = TranslationStatus.Pending;
        request.JobType = TranslationJobType.Translation;
        request.ErrorMessage = null;
        request.StackTrace = null;
        await _dbContext.SaveChangesAsync();
        await _eventService.LogEvent(request.Id, TranslationStatus.Pending, "Re-translate queued");

        try
        {
            string jobId = _backgroundJobClient.Enqueue<RetranslateJob>(job =>
                job.Execute(request.Id, distinctPositions, queueProofread, CancellationToken.None));
            await _translationRequestService.UpdateTranslationRequest(request, TranslationStatus.Pending, jobId);
            await _translationRequestService.UpdateActiveCount();

            return $"Re-translating {distinctPositions.Count} lines of translation request with id {id}, new job id {jobId}";
        }
        catch (BackgroundJobClientException exception)
        {
            await _translationRequestService.FailTranslationRequest(request, exception.GetBaseException());
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<bool> QueueUntranslated(int id, bool queueProofread)
    {
        List<int> positions = (await _dbContext.TranslationRequestLines
                .Where(line => line.TranslationRequestId == id)
                .OrderBy(line => line.Id)
                .Select(line => new { line.Position, line.Source, line.Target })
                .ToListAsync())
            .GroupBy(line => line.Position)
            .Select(group => group.Last())
            .Where(line => UntranslatedLineDetector.IsUntranslated(line.Source, line.Target))
            .Select(line => line.Position)
            .ToList();
        if (positions.Count == 0)
        {
            return false;
        }

        return await Queue(id, positions, queueProofread) != null;
    }
}
