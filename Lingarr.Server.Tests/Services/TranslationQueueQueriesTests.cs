using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Lingarr.Core.Data;
using Lingarr.Core.Entities;
using Lingarr.Core.Enum;
using Lingarr.Server.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Lingarr.Server.Tests.Services;

public class TranslationQueueQueriesTests : IDisposable
{
    private readonly LingarrDbContext _dbContext;

    public TranslationQueueQueriesTests()
    {
        DbContextOptions<LingarrDbContext> options = new DbContextOptionsBuilder<LingarrDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        _dbContext = new LingarrDbContext(options);
    }

    public void Dispose()
    {
        _dbContext.Dispose();
    }

    private TranslationRequest Add(bool isPriority, DateTimeOffset queuedAt, TranslationStatus status = TranslationStatus.Pending)
    {
        TranslationRequest request = new()
        {
            Title = "Request",
            SourceLanguage = "en",
            TargetLanguage = "nl",
            MediaType = MediaType.Movie,
            Status = status,
            IsPriority = isPriority,
            QueuedAt = queuedAt
        };
        _dbContext.TranslationRequests.Add(request);
        _dbContext.SaveChanges();
        return request;
    }

    [Fact]
    public async Task GetQueuePositions_RunsPriorityFirstThenByQueuedAt()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        TranslationRequest automationOld = Add(false, now.AddMinutes(-10));
        TranslationRequest automationNew = Add(false, now.AddMinutes(-5));
        TranslationRequest manual = Add(true, now);
        Add(false, now.AddMinutes(-20), TranslationStatus.Completed);

        Dictionary<int, int> positions = await TranslationQueueQueries.GetQueuePositions(_dbContext);

        Assert.Equal(3, positions.Count);
        Assert.Equal(1, positions[manual.Id]);
        Assert.Equal(2, positions[automationOld.Id]);
        Assert.Equal(3, positions[automationNew.Id]);
    }
}
