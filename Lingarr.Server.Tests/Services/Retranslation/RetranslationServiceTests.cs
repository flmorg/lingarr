using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Lingarr.Core.Data;
using Lingarr.Core.Entities;
using Lingarr.Core.Enum;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Services.Retranslation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Lingarr.Server.Tests.Services.Retranslation;

public class RetranslationServiceTests : IDisposable
{
    private readonly LingarrDbContext _dbContext;
    private readonly Mock<IBackgroundJobClient> _jobClientMock = new();
    private readonly Mock<ITranslationRequestService> _requestServiceMock = new();
    private readonly RetranslationService _service;

    public RetranslationServiceTests()
    {
        DbContextOptions<LingarrDbContext> options = new DbContextOptionsBuilder<LingarrDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        _dbContext = new LingarrDbContext(options);
        _jobClientMock
            .Setup(client => client.Create(It.IsAny<Job>(), It.IsAny<IState>()))
            .Returns("job-7");
        _service = new RetranslationService(
            NullLogger<RetranslationService>.Instance,
            _dbContext,
            _jobClientMock.Object,
            _requestServiceMock.Object,
            new Mock<ITranslationRequestEventService>().Object);
    }

    public void Dispose()
    {
        _dbContext.Dispose();
    }

    private async Task<TranslationRequest> AddRequest(TranslationStatus status, string? translatedSubtitle = "/media/a.nl.srt")
    {
        TranslationRequest request = new()
        {
            Title = "Request",
            SourceLanguage = "en",
            TargetLanguage = "nl",
            MediaType = MediaType.Movie,
            Status = status,
            SubtitleToTranslate = "/media/a.en.srt",
            TranslatedSubtitle = translatedSubtitle
        };
        _dbContext.TranslationRequests.Add(request);
        await _dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);
        return request;
    }

    [Fact]
    public async Task Queue_CompletedRequest_QueuesJobAndSetsPending()
    {
        TranslationRequest request = await AddRequest(TranslationStatus.Completed);

        string? result = await _service.Queue(request.Id, [3, 3, 5]);

        Assert.NotNull(result);
        Assert.Equal(TranslationStatus.Pending, request.Status);
        _jobClientMock.Verify(client => client.Create(It.IsAny<Job>(), It.IsAny<IState>()), Times.Once);
    }

    [Theory]
    [InlineData(TranslationStatus.Pending)]
    [InlineData(TranslationStatus.InProgress)]
    [InlineData(TranslationStatus.Cancelled)]
    public async Task Queue_RequestNotFinished_ReturnsNull(TranslationStatus status)
    {
        TranslationRequest request = await AddRequest(status);

        Assert.Null(await _service.Queue(request.Id, [1]));
        _jobClientMock.Verify(client => client.Create(It.IsAny<Job>(), It.IsAny<IState>()), Times.Never);
    }

    [Fact]
    public async Task Queue_WithoutTranslatedSubtitle_ReturnsNull()
    {
        TranslationRequest request = await AddRequest(TranslationStatus.Failed, null);

        Assert.Null(await _service.Queue(request.Id, [1]));
    }

    [Fact]
    public async Task Queue_NoPositions_ReturnsNull()
    {
        TranslationRequest request = await AddRequest(TranslationStatus.Completed);

        Assert.Null(await _service.Queue(request.Id, new List<int>()));
    }

    [Fact]
    public async Task QueueUntranslated_UsesLatestLinePerPosition()
    {
        TranslationRequest request = await AddRequest(TranslationStatus.Completed);
        _dbContext.TranslationRequestLines.AddRange(
            new TranslationRequestLine { TranslationRequestId = request.Id, Position = 1, Source = "Hello there", Target = "Hello there" },
            new TranslationRequestLine { TranslationRequestId = request.Id, Position = 1, Source = "Hello there", Target = "Hallo daar" },
            new TranslationRequestLine { TranslationRequestId = request.Id, Position = 2, Source = "Go now", Target = "go  now" });
        await _dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        bool queued = await _service.QueueUntranslated(request.Id, false);

        Assert.True(queued);
        _jobClientMock.Verify(client => client.Create(It.IsAny<Job>(), It.IsAny<IState>()), Times.Once);
    }

    [Fact]
    public async Task QueueUntranslated_AllTranslated_QueuesNothing()
    {
        TranslationRequest request = await AddRequest(TranslationStatus.Completed);
        _dbContext.TranslationRequestLines.Add(
            new TranslationRequestLine { TranslationRequestId = request.Id, Position = 1, Source = "Hello there", Target = "Hallo daar" });
        await _dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.False(await _service.QueueUntranslated(request.Id, false));
    }
}
