using Hangfire;
using Hangfire.Storage;
using Hangfire.Storage.Monitoring;
using Lingarr.Core.Configuration;
using Lingarr.Core.Data;
using Lingarr.Core.Entities;
using Lingarr.Core.Enum;
using Lingarr.Server.Hubs;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Jobs;
using Lingarr.Server.Models.TranslationRequests;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Lingarr.Server.Services;

public class TranslationQueueService : ITranslationQueueService
{
    private static readonly TimeSpan PausedRecheckDelay = TimeSpan.FromMinutes(1);
    private readonly LingarrDbContext _dbContext;
    private readonly ISettingService _settingService;
    private readonly IBackgroundJobClient _backgroundJobClient;
    private readonly IHubContext<TranslationRequestsHub> _hubContext;

    public TranslationQueueService(
        LingarrDbContext dbContext,
        ISettingService settingService,
        IBackgroundJobClient backgroundJobClient,
        IHubContext<TranslationRequestsHub> hubContext)
    {
        _dbContext = dbContext;
        _settingService = settingService;
        _backgroundJobClient = backgroundJobClient;
        _hubContext = hubContext;
    }

    /// <inheritdoc />
    public async Task<bool> IsPaused()
    {
        return await _settingService.GetSetting(SettingKeys.Translation.TranslationQueuePaused) == "true";
    }

    /// <inheritdoc />
    public async Task SetPaused(bool paused)
    {
        await _settingService.SetSetting(
            SettingKeys.Translation.TranslationQueuePaused,
            paused ? "true" : "false");

        if (!paused)
        {
            RequeueDeferredJobs();
        }

        await _hubContext.Clients.Group("TranslationRequests").SendAsync("QueuePaused", paused);
    }

    /// <inheritdoc />
    public async Task Defer(TranslationRequest translationRequest)
    {
        TranslationStatus? status = await _dbContext.TranslationRequests
            .Where(request => request.Id == translationRequest.Id)
            .Select(request => (TranslationStatus?)request.Status)
            .FirstOrDefaultAsync();
        if (status is not (TranslationStatus.Pending or TranslationStatus.InProgress))
        {
            return;
        }

        string jobId = _backgroundJobClient.Schedule<TranslationJob>(
            job => job.Execute(translationRequest, CancellationToken.None),
            PausedRecheckDelay);

        await _dbContext.TranslationRequests
            .Where(request => request.Id == translationRequest.Id)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(request => request.JobId, jobId)
                .SetProperty(request => request.Status, TranslationStatus.Pending));
    }

    /// <inheritdoc />
    public async Task<TranslationQueueStatus> GetStatus()
    {
        int pendingCount = await _dbContext.TranslationRequests
            .CountAsync(request => request.Status == TranslationStatus.Pending);
        var inProgress = await _dbContext.TranslationRequests
            .Where(request => request.Status == TranslationStatus.InProgress)
            .Select(request => new { request.TotalLines, request.ProcessedLines })
            .ToListAsync();
        List<int?> pendingTotalLines = await _dbContext.TranslationRequests
            .Where(request => request.Status == TranslationStatus.Pending)
            .Select(request => request.TotalLines)
            .ToListAsync();
        List<TranslationRun> recentRuns = await TranslationQueueQueries.GetRecentRuns(_dbContext);
        int inProgressRemainingLines = inProgress.Sum(request =>
            Math.Max(0, (request.TotalLines ?? 0) - (request.ProcessedLines ?? 0)));

        return new TranslationQueueStatus
        {
            PendingCount = pendingCount,
            InProgressCount = inProgress.Count,
            LinesPerMinute = TranslationQueueEstimator.GetLinesPerMinute(recentRuns),
            EstimatedSecondsRemaining = TranslationQueueEstimator.GetEstimatedSecondsRemaining(
                pendingTotalLines,
                inProgressRemainingLines,
                recentRuns),
            Paused = await IsPaused()
        };
    }

    private void RequeueDeferredJobs()
    {
        IMonitoringApi monitoringApi = JobStorage.Current.GetMonitoringApi();
        IEnumerable<string> deferredJobIds = monitoringApi.ScheduledJobs(0, int.MaxValue)
            .Where(scheduledJob => scheduledJob.Value?.Job?.Type == typeof(TranslationJob))
            .Select(scheduledJob => scheduledJob.Key);

        foreach (string jobId in deferredJobIds)
        {
            _backgroundJobClient.Requeue(jobId);
        }
    }
}
