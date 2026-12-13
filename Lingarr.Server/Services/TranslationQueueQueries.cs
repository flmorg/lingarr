using Lingarr.Core.Data;
using Lingarr.Core.Enum;
using Lingarr.Server.Models.TranslationRequests;
using Microsoft.EntityFrameworkCore;

namespace Lingarr.Server.Services;

public static class TranslationQueueQueries
{
    private const int RecentRunCount = 10;

    public static async Task<Dictionary<int, int>> GetQueuePositions(LingarrDbContext dbContext)
    {
        var pending = await dbContext.TranslationRequests
            .Where(request => request.Status == TranslationStatus.Pending)
            .Select(request => new
            {
                request.Id,
                request.IsPriority,
                QueuedAt = request.QueuedAt ?? request.CreatedAt
            })
            .ToListAsync();

        return pending
            .OrderByDescending(request => request.IsPriority)
            .ThenBy(request => request.QueuedAt)
            .ThenBy(request => request.Id)
            .Select((request, index) => new { request.Id, Position = index + 1 })
            .ToDictionary(request => request.Id, request => request.Position);
    }

    public static async Task<Dictionary<int, DateTimeOffset>> GetStartedAt(
        LingarrDbContext dbContext,
        IReadOnlyCollection<int> requestIds)
    {
        var events = await dbContext.TranslationRequestEvents
            .Where(requestEvent => requestIds.Contains(requestEvent.TranslationRequestId) &&
                                   requestEvent.Status == TranslationStatus.InProgress)
            .Select(requestEvent => new { requestEvent.TranslationRequestId, requestEvent.CreatedAt })
            .ToListAsync();

        return events
            .GroupBy(requestEvent => requestEvent.TranslationRequestId)
            .ToDictionary(group => group.Key, group => group.Max(requestEvent => requestEvent.CreatedAt));
    }

    public static async Task<List<TranslationRun>> GetRecentRuns(LingarrDbContext dbContext)
    {
        var completed = await dbContext.TranslationRequests
            .Where(request => request.Status == TranslationStatus.Completed &&
                              request.JobType != TranslationJobType.Proofread &&
                              request.TotalLines > 0 &&
                              request.CompletedAt != null)
            .OrderByDescending(request => request.CompletedAt)
            .Take(RecentRunCount)
            .Select(request => new { request.Id, request.TotalLines, request.CompletedAt })
            .ToListAsync();

        Dictionary<int, DateTimeOffset> startedAt = await GetStartedAt(
            dbContext,
            completed.Select(request => request.Id).ToList());

        List<TranslationRun> runs = [];
        foreach (var request in completed)
        {
            if (startedAt.TryGetValue(request.Id, out DateTimeOffset started) &&
                request.CompletedAt > started)
            {
                runs.Add(new TranslationRun(request.TotalLines!.Value, request.CompletedAt.Value - started));
            }
        }

        return runs;
    }
}
