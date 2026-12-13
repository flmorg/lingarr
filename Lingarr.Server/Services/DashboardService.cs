using Lingarr.Core.Data;
using Lingarr.Core.Enum;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Interfaces.Services.Translation;
using Lingarr.Server.Models.Api;
using Microsoft.EntityFrameworkCore;

namespace Lingarr.Server.Services;

public class DashboardService : IDashboardService
{
    private const int RecentFailureCount = 5;

    private readonly LingarrDbContext _dbContext;
    private readonly ITranslationServiceHealthService _healthService;

    public DashboardService(LingarrDbContext dbContext, ITranslationServiceHealthService healthService)
    {
        _dbContext = dbContext;
        _healthService = healthService;
    }

    /// <inheritdoc />
    public async Task<DashboardOverviewResponse> GetOverview(CancellationToken cancellationToken)
    {
        List<DashboardActiveRequest> inProgress = await _dbContext.TranslationRequests
            .Where(request => request.Status == TranslationStatus.InProgress)
            .OrderBy(request => request.Id)
            .Select(request => new DashboardActiveRequest
            {
                Id = request.Id,
                Title = request.Title,
                Progress = request.Progress,
                ProcessedLines = request.ProcessedLines,
                TotalLines = request.TotalLines
            })
            .ToListAsync(cancellationToken);

        int pendingCount = await _dbContext.TranslationRequests
            .CountAsync(request => request.Status == TranslationStatus.Pending, cancellationToken);

        var failures = await _dbContext.TranslationRequests
            .Where(request => request.Status == TranslationStatus.Failed)
            .OrderByDescending(request => request.UpdatedAt)
            .Take(RecentFailureCount)
            .Select(request => new
            {
                request.Id,
                request.Title,
                request.CompletedAt,
                request.UpdatedAt,
                request.ErrorMessage
            })
            .ToListAsync(cancellationToken);

        return new DashboardOverviewResponse
        {
            InProgress = inProgress,
            PendingCount = pendingCount,
            RecentFailures = failures
                .Select(failure => new DashboardFailure
                {
                    Id = failure.Id,
                    Title = failure.Title,
                    FailedAt = failure.CompletedAt ?? failure.UpdatedAt,
                    Error = FirstLine(failure.ErrorMessage)
                })
                .ToList(),
            Services = await _healthService.GetStates(cancellationToken)
        };
    }

    private static string? FirstLine(string? message)
    {
        return message?
            .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault();
    }
}
