using System;
using System.IO;
using System.Threading.Tasks;
using Hangfire;
using Lingarr.Core.Data;
using Lingarr.Core.Entities;
using Lingarr.Core.Enum;
using Lingarr.Server.Hubs;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Interfaces.Services.Translation;
using Lingarr.Server.Models.FileSystem;
using Lingarr.Server.Services;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Lingarr.Server.Tests.Services;

public class TranslationRequestServicePathTests : IDisposable
{
    private readonly LingarrDbContext _dbContext;
    private readonly TranslationRequestService _service;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "lingarr-media");

    public TranslationRequestServicePathTests()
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
            new Mock<ITranslationRequestEventService>().Object,
            NullLogger<TranslationRequestService>.Instance);
    }

    public void Dispose()
    {
        _dbContext.Dispose();
    }

    private async Task<Movie> AddMovie(string folder)
    {
        Movie movie = new Movie
        {
            RadarrId = 1,
            Title = "Movie",
            FileName = "movie.mkv",
            Path = folder,
            DateAdded = DateTimeOffset.UtcNow
        };
        _dbContext.Movies.Add(movie);
        await _dbContext.SaveChangesAsync();
        return movie;
    }

    private static TranslateAbleSubtitle Request(int mediaId, string path, MediaType mediaType = MediaType.Movie)
    {
        return new TranslateAbleSubtitle
        {
            MediaId = mediaId,
            SubtitlePath = path,
            SourceLanguage = "en",
            TargetLanguage = "ro",
            MediaType = mediaType,
            SubtitleFormat = ".srt"
        };
    }

    [Fact]
    public async Task IsSubtitlePathAllowed_SubtitleInMovieFolder_ReturnsTrue()
    {
        string folder = Path.Combine(_root, "Movie (2020)");
        Movie movie = await AddMovie(folder);

        Assert.True(await _service.IsSubtitlePathAllowed(Request(movie.Id, Path.Combine(folder, "movie.en.srt"))));
    }

    [Fact]
    public async Task IsSubtitlePathAllowed_TraversalOutsideFolder_ReturnsFalse()
    {
        string folder = Path.Combine(_root, "Movie (2020)");
        Movie movie = await AddMovie(folder);

        Assert.False(await _service.IsSubtitlePathAllowed(
            Request(movie.Id, Path.Combine(folder, "..", "..", "etc", "x.srt"))));
    }

    [Fact]
    public async Task IsSubtitlePathAllowed_SiblingFolderWithSamePrefix_ReturnsFalse()
    {
        string folder = Path.Combine(_root, "Movie");
        Movie movie = await AddMovie(folder);

        Assert.False(await _service.IsSubtitlePathAllowed(
            Request(movie.Id, Path.Combine(_root, "Movie2", "movie.en.srt"))));
    }

    [Fact]
    public async Task IsSubtitlePathAllowed_UnsupportedExtension_ReturnsFalse()
    {
        string folder = Path.Combine(_root, "Movie (2020)");
        Movie movie = await AddMovie(folder);

        Assert.False(await _service.IsSubtitlePathAllowed(Request(movie.Id, Path.Combine(folder, "movie.mkv"))));
    }

    [Fact]
    public async Task IsSubtitlePathAllowed_UnknownMedia_ReturnsFalse()
    {
        Assert.False(await _service.IsSubtitlePathAllowed(Request(999, Path.Combine(_root, "a.srt"))));
    }

    [Fact]
    public async Task IsSubtitlePathAllowed_EpisodeUsesSeasonFolderWhenEpisodePathEmpty()
    {
        string seasonFolder = Path.Combine(_root, "Show", "Season 1");
        Show show = new Show
        {
            SonarrId = 1,
            Title = "Show",
            Path = Path.Combine(_root, "Show"),
            DateAdded = DateTimeOffset.UtcNow
        };
        Season season = new Season { SeasonNumber = 1, Path = seasonFolder, Show = show };
        Episode episode = new Episode { SonarrId = 1, EpisodeNumber = 1, Title = "E1", Path = "", Season = season };
        _dbContext.Episodes.Add(episode);
        await _dbContext.SaveChangesAsync();

        Assert.True(await _service.IsSubtitlePathAllowed(
            Request(episode.Id, Path.Combine(seasonFolder, "e1.en.ass"), MediaType.Episode)));
    }
}
