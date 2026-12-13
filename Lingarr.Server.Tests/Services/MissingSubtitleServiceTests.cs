using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Lingarr.Contracts.Models;
using Lingarr.Core.Configuration;
using Lingarr.Core.Data;
using Lingarr.Core.Entities;
using Lingarr.Core.Enum;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Models;
using Lingarr.Server.Models.Api;
using Lingarr.Server.Models.FileSystem;
using Lingarr.Server.Services;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace Lingarr.Server.Tests.Services;

public class MissingSubtitleServiceTests
{
    [Fact]
    public async Task GetMissing_ListsMovieWithSourceSubtitleAndNoTargetSubtitle()
    {
        DbContextOptions<LingarrDbContext> options = new DbContextOptionsBuilder<LingarrDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using LingarrDbContext context = new(options);
        context.Movies.Add(new Movie
        {
            RadarrId = 1, Title = "Movie", FileName = "Movie", Path = "/movie", DateAdded = null
        });
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Subtitles source = new() { FileName = "Movie.en", Language = "en" };
        List<Subtitles> subtitles = new() { source };
        Mock<ISubtitleService> subtitleService = new();
        subtitleService.Setup(s => s.GetSubtitles("/movie", "Movie")).ReturnsAsync(subtitles);
        subtitleService
            .Setup(s => s.SelectSourceSubtitle(subtitles, It.IsAny<IReadOnlyList<string>>()))
            .Returns(new SelectedSourceSubtitle { Subtitle = source, SourceLanguage = "en", AvailableLanguages = new HashSet<string> { "en" } });
        subtitleService
            .Setup(s => s.TargetSubtitleExists(subtitles, "ro", source, false))
            .Returns(false);
        Mock<ISettingService> settingService = new();
        settingService
            .Setup(s => s.GetSettingAsJson<SourceLanguage>(SettingKeys.Translation.SourceLanguages))
            .ReturnsAsync(new List<SourceLanguage> { new() { Name = "English", Code = "en" } });
        settingService
            .Setup(s => s.GetSettingAsJson<TargetLanguage>(SettingKeys.Translation.TargetLanguages))
            .ReturnsAsync(new List<TargetLanguage> { new() { Name = "Romanian", Code = "ro" } });
        MissingSubtitleService service = new(context, subtitleService.Object, settingService.Object);

        MissingSubtitleResult result = await service.GetMissing(1, 50, true);

        MissingSubtitleItem item = Assert.Single(result.Items);
        Assert.Equal(MediaType.Movie, item.MediaType);
        Assert.Equal("en", item.SourceLanguage);
        Assert.Equal(["ro"], item.MissingLanguages);
        Assert.Equal(1, result.TotalCount);
    }
}
