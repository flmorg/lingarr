using System;
using System.Threading.Tasks;
using Hangfire;
using Lingarr.Core.Data;
using Lingarr.Core.Entities;
using Lingarr.Core.Enum;
using Lingarr.Server.Hubs;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Interfaces.Services.Translation;
using Lingarr.Server.Services;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Lingarr.Server.Tests.Services;

public class TranslationRequestServiceRemoveTests : IDisposable
{
    private readonly LingarrDbContext _dbContext;
    private readonly Mock<ITranslationRequestEventService> _eventServiceMock = new();
    private readonly TranslationRequestService _service;

    public TranslationRequestServiceRemoveTests()
    {
        DbContextOptions<LingarrDbContext> options = new DbContextOptionsBuilder<LingarrDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        _dbContext = new LingarrDbContext(options);

        _service = new TranslationRequestService(
            _dbContext,
            new Mock<IBackgroundJobClient>().Object,
            new Mock<IHubContext<TranslationRequestsHub>> { DefaultValue = DefaultValue.Mock }.Object,
            new Mock<ITranslationServiceFactory>().Object,
            new Mock<ITranslationServiceInstanceService>().Object,
            new Mock<IProgressService>().Object,
            new Mock<IStatisticsService>().Object,
            new Mock<IMediaService>().Object,
            new Mock<ISettingService>().Object,
            new Mock<ISubtitleService>().Object,
            _eventServiceMock.Object,
            NullLogger<TranslationRequestService>.Instance);
    }

    public void Dispose()
    {
        _dbContext.Dispose();
    }

    private async Task<TranslationRequest> AddRequest(TranslationStatus status)
    {
        TranslationRequest request = new()
        {
            Title = "Request",
            SourceLanguage = "en",
            TargetLanguage = "nl",
            MediaType = MediaType.Movie,
            Status = status,
            JobId = "job-1"
        };
        _dbContext.TranslationRequests.Add(request);
        await _dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);
        return request;
    }

    [Theory]
    [InlineData(TranslationStatus.Pending)]
    [InlineData(TranslationStatus.InProgress)]
    public async Task RemoveTranslationRequest_WithActiveRequest_CancelsBeforeRemoving(TranslationStatus status)
    {
        TranslationRequest request = await AddRequest(status);

        await _service.RemoveTranslationRequest(request);

        _eventServiceMock.Verify(
            eventService => eventService.LogEvent(request.Id, TranslationStatus.Cancelled, "Translation was cancelled"),
            Times.Once);
        Assert.Empty(_dbContext.TranslationRequests);
    }

    [Fact]
    public async Task RemoveTranslationRequest_WithFinishedRequest_DoesNotCancel()
    {
        TranslationRequest request = await AddRequest(TranslationStatus.Completed);

        await _service.RemoveTranslationRequest(request);

        _eventServiceMock.Verify(
            eventService => eventService.LogEvent(It.IsAny<int>(), TranslationStatus.Cancelled, It.IsAny<string?>()),
            Times.Never);
        Assert.Empty(_dbContext.TranslationRequests);
    }
}
