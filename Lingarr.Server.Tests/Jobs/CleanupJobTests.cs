using System;
using System.Linq;
using System.Threading.Tasks;
using Lingarr.Core.Configuration;
using Lingarr.Core.Data;
using Lingarr.Core.Entities;
using Lingarr.Core.Enum;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Jobs;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Lingarr.Server.Tests.Jobs;

public class CleanupJobTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly LingarrDbContext _dbContext;
    private readonly CleanupJob _job;

    public CleanupJobTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        DbContextOptions<LingarrDbContext> options = new DbContextOptionsBuilder<LingarrDbContext>()
            .UseSqlite(_connection)
            .Options;
        _dbContext = new LingarrDbContext(options);
        _dbContext.Database.EnsureCreated();

        Mock<ISettingService> settingServiceMock = new();
        settingServiceMock
            .Setup(settingService => settingService.GetSetting(SettingKeys.Automation.TranslationRequestRetentionDays))
            .ReturnsAsync("7");

        _job = new CleanupJob(
            _dbContext,
            new Mock<IScheduleService>().Object,
            settingServiceMock.Object,
            NullLogger<CleanupJob>.Instance);
    }

    public void Dispose()
    {
        _dbContext.Dispose();
        _connection.Dispose();
    }

    private async Task<TranslationRequest> AddRequest(TranslationStatus status, int ageDays)
    {
        TranslationRequest request = new()
        {
            Title = $"Request {status} {ageDays}",
            SourceLanguage = "en",
            TargetLanguage = "nl",
            MediaType = MediaType.Movie,
            Status = status
        };
        _dbContext.TranslationRequests.Add(request);
        await _dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        _dbContext.TranslationRequestLines.Add(new TranslationRequestLine
        {
            TranslationRequestId = request.Id,
            Position = 1,
            Source = "source",
            Target = "target"
        });
        await _dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        DateTimeOffset createdAt = DateTimeOffset.UtcNow.AddDays(-ageDays);
        await _dbContext.TranslationRequests
            .Where(stored => stored.Id == request.Id)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(stored => stored.CreatedAt, createdAt),
                TestContext.Current.CancellationToken);
        return request;
    }

    private Task<int> LineCount(int requestId)
    {
        return _dbContext.TranslationRequestLines
            .CountAsync(line => line.TranslationRequestId == requestId, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Execute_KeepsActiveRequestsAndTheirLines()
    {
        TranslationRequest pending = await AddRequest(TranslationStatus.Pending, 30);
        TranslationRequest inProgress = await AddRequest(TranslationStatus.InProgress, 30);

        await _job.Execute();

        Assert.Equal(2, await _dbContext.TranslationRequests.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(1, await LineCount(pending.Id));
        Assert.Equal(1, await LineCount(inProgress.Id));
    }

    [Fact]
    public async Task Execute_KeepsRequestRowsAndPrunesOldFinishedLines()
    {
        TranslationRequest oldCompleted = await AddRequest(TranslationStatus.Completed, 30);
        TranslationRequest oldFailed = await AddRequest(TranslationStatus.Failed, 30);
        TranslationRequest recentCompleted = await AddRequest(TranslationStatus.Completed, 1);

        await _job.Execute();

        Assert.Equal(3, await _dbContext.TranslationRequests.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0, await LineCount(oldCompleted.Id));
        Assert.Equal(0, await LineCount(oldFailed.Id));
        Assert.Equal(1, await LineCount(recentCompleted.Id));
    }
}
