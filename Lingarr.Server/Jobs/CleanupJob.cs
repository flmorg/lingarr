using Hangfire;
using Lingarr.Core.Configuration;
using Lingarr.Core.Data;
using Lingarr.Core.Enum;
using Lingarr.Server.Filters;
using Lingarr.Server.Interfaces.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Extensions;

namespace Lingarr.Server.Jobs;

public class CleanupJob
{
    private readonly LingarrDbContext _dbContext;
    private readonly ILogger<CleanupJob> _logger;
    private readonly IScheduleService _scheduleService;
    private readonly ISettingService _settingService;

    public CleanupJob(
        LingarrDbContext dbContext,
        IScheduleService scheduleService,
        ISettingService settingService,
        ILogger<CleanupJob> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
        _scheduleService = scheduleService;
        _settingService = settingService;
    }

    [AutomaticRetry(Attempts = 0)]
    [Queue("system")]
    public async Task Execute()
    {
        string jobName = JobContextFilter.GetCurrentJobTypeName();
        await _scheduleService.UpdateJobState(jobName, JobStatus.Processing.GetDisplayName());

        string? retentionSetting = await _settingService.GetSetting(SettingKeys.Automation.TranslationRequestRetentionDays);
        int retentionDays = int.TryParse(retentionSetting, out int parsedDays) && parsedDays > 0 ? parsedDays : 7;
        DateTimeOffset cutoff = DateTimeOffset.UtcNow.AddDays(-retentionDays);

        int removedLines = await _dbContext.TranslationRequestLines
            .Where(line => line.TranslationRequest.CreatedAt < cutoff
                           && line.TranslationRequest.Status != TranslationStatus.Pending
                           && line.TranslationRequest.Status != TranslationStatus.InProgress)
            .ExecuteDeleteAsync();

        await _scheduleService.UpdateJobState(jobName, JobStatus.Succeeded.GetDisplayName());
        _logger.LogInformation("Removed {Count} translation request lines older than {Days} days.", removedLines, retentionDays);
    }
}
