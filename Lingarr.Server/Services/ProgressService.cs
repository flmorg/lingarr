using System.Collections.Concurrent;
using Lingarr.Contracts.Models;
using Lingarr.Core.Enum;
using Lingarr.Core.Data;
using Lingarr.Core.Entities;
using Lingarr.Server.Hubs;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Models;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Extensions;

namespace Lingarr.Server.Services;

public class ProgressService : IProgressService
{
    private static readonly TimeSpan WriteInterval = TimeSpan.FromSeconds(1);
    private static readonly ConcurrentDictionary<int, (DateTimeOffset WrittenAt, TranslationStatus Status)> LastWrites = new();
    private readonly IHubContext<TranslationRequestsHub> _hubContext;
    private readonly LingarrDbContext _dbContext;

    public ProgressService(
        IHubContext<TranslationRequestsHub> hubContext,
        LingarrDbContext dbContext)
    {
        _hubContext = hubContext;
        _dbContext = dbContext;
    }

    /// <inheritdoc />
    public Task Emit(TranslationRequest translationRequest, int progress)
    {
        return Emit(translationRequest, progress, null, null);
    }

    /// <inheritdoc />
    public async Task Emit(TranslationRequest translationRequest, int progress, int? processedLines, int? totalLines)
    {
        translationRequest.Progress = progress;
        translationRequest.ProcessedLines = processedLines;
        translationRequest.TotalLines = totalLines;
        if (ShouldWrite(translationRequest, progress))
        {
            await _dbContext.TranslationRequests
                .Where(request => request.Id == translationRequest.Id)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(request => request.Progress, progress)
                    .SetProperty(request => request.ProcessedLines, processedLines)
                    .SetProperty(request => request.TotalLines, totalLines));
        }

        await _hubContext.Clients.Group("TranslationRequests").SendAsync("RequestProgress", new
        {
            translationRequest.Id,
            translationRequest.JobId,
            translationRequest.CompletedAt,
            translationRequest.ErrorMessage,
            translationRequest.StackTrace,
            translationRequest.ProofreadChangedLines,
            translationRequest.ProofreadCheckedLines,
            translationRequest.JobType,
            Status = translationRequest.Status.GetDisplayName(),
            Progress = progress,
            ProcessedLines = processedLines,
            TotalLines = totalLines
        });
    }

    private static bool ShouldWrite(TranslationRequest translationRequest, int progress)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        if (progress is 0 or 100)
        {
            LastWrites.TryRemove(translationRequest.Id, out _);
            return true;
        }

        if (LastWrites.TryGetValue(translationRequest.Id, out (DateTimeOffset WrittenAt, TranslationStatus Status) last)
            && last.Status == translationRequest.Status
            && now - last.WrittenAt < WriteInterval)
        {
            return false;
        }

        LastWrites[translationRequest.Id] = (now, translationRequest.Status);
        return true;
    }

    /// <inheritdoc />
    public async Task EmitLine(
        TranslationRequest request,
        int position,
        string source,
        string target,
        string? service = null,
        LanguagePair? pair = null)
    {
        var fallback = GetFallbackPair(pair);
        _dbContext.TranslationRequestLines.Add(new TranslationRequestLine
        {
            TranslationRequestId = request.Id,
            Position = position,
            Source = source,
            Target = target,
            Service = service,
            MatchedSource = fallback?.Source,
            MatchedTarget = fallback?.Target,
            Tier = fallback?.Tier
        });
        await _dbContext.SaveChangesAsync();

        await _hubContext.Clients.Group("TranslationRequests").SendAsync("LineTranslated", new
        {
            request.Id,
            Position = position,
            Source = source,
            Target = target,
            Service = service,
            MatchedSource = fallback?.Source,
            MatchedTarget = fallback?.Target,
            Tier = fallback?.Tier.ToString()
        });
    }

    /// <inheritdoc />
    public async Task EmitLines(TranslationRequest request, List<TranslatedLineData> lines)
    {
        foreach (var line in lines)
        {
            var fallback = GetFallbackPair(line.Pair);
            _dbContext.TranslationRequestLines.Add(new TranslationRequestLine
            {
                TranslationRequestId = request.Id,
                Position = line.Position,
                Source = line.Source,
                Target = line.Target,
                Service = line.Service,
                MatchedSource = fallback?.Source,
                MatchedTarget = fallback?.Target,
                Tier = fallback?.Tier
            });
        }
        await _dbContext.SaveChangesAsync();

        foreach (var line in lines)
        {
            var fallback = GetFallbackPair(line.Pair);
            await _hubContext.Clients.Group("TranslationRequests").SendAsync("LineTranslated", new
            {
                request.Id,
                line.Position,
                line.Source,
                line.Target,
                line.Service,
                MatchedSource = fallback?.Source,
                MatchedTarget = fallback?.Target,
                Tier = fallback?.Tier.ToString()
            });
        }
    }

    /// <inheritdoc />
    public async Task EmitProofreadLine(
        TranslationRequest request,
        int position,
        string source,
        string target,
        string? service,
        bool fromProofreadJob)
    {
        var line = await _dbContext.TranslationRequestLines
            .Where(requestLine => requestLine.TranslationRequestId == request.Id && requestLine.Position == position)
            .OrderByDescending(requestLine => requestLine.Id)
            .FirstOrDefaultAsync();

        var proofreadChanged = fromProofreadJob || (line != null && line.ProofreadChanged);
        if (line == null)
        {
            _dbContext.TranslationRequestLines.Add(new TranslationRequestLine
            {
                TranslationRequestId = request.Id,
                Position = position,
                Source = source,
                Target = target,
                Service = service,
                ProofreadChanged = proofreadChanged
            });
        }
        else
        {
            if (line.Target != target)
            {
                line.PreviousTarget ??= line.Target;
            }
            line.Target = target;
            line.ProofreadChanged = proofreadChanged;
            if (service != null)
            {
                line.Service = service;
            }
        }
        await _dbContext.SaveChangesAsync();

        await _hubContext.Clients.Group("TranslationRequests").SendAsync("LineProofread", new
        {
            request.Id,
            Position = position,
            Source = source,
            Target = target,
            Service = service,
            ProofreadChanged = proofreadChanged,
            PreviousTarget = line?.PreviousTarget
        });
    }

    /// <summary>
    /// Returns the pair when the service translated against a fallback variant of the requested
    /// codes, or null when the match was exact (so no fallback columns need to be persisted).
    /// </summary>
    private static LanguagePair? GetFallbackPair(LanguagePair? pair)
    {
        if (pair == null || pair.Tier == MatchTier.Exact)
        {
            return null;
        }
        return pair;
    }
}