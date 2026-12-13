using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Lingarr.Core.Configuration;
using Lingarr.Core.Data;
using Lingarr.Core.Entities;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Models;
using Lingarr.Server.Models.Api;
using Lingarr.Server.Models.FileSystem;
using Lingarr.Server.Services;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace Lingarr.Server.Tests.Services;

public class ShowCoverageServiceTests
{
    [Fact]
    public async Task GetCoverage_CountsEpisodesWithTargetSubtitleAndListsEachSeasonOnce()
    {
        DbContextOptions<LingarrDbContext> options = new DbContextOptionsBuilder<LingarrDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using LingarrDbContext context = new(options);
        Show show = new() { SonarrId = 1, Title = "Show", Path = "/show", DateAdded = null };
        Season season = new() { SeasonNumber = 1, Path = "/show/s1", Show = show };
        season.Episodes.Add(new Episode { SonarrId = 1, EpisodeNumber = 1, Title = "One", FileName = "Show.S01E01", Season = season });
        season.Episodes.Add(new Episode { SonarrId = 2, EpisodeNumber = 2, Title = "Two", FileName = "Show.S01E02", Season = season });
        season.Episodes.Add(new Episode { SonarrId = 3, EpisodeNumber = 3, Title = "Three", FileName = "Show.S01E03", Season = season });
        show.Seasons.Add(season);
        context.Shows.Add(show);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Mock<ISubtitleService> subtitleService = new();
        subtitleService.Setup(s => s.GetAllSubtitles("/show/s1")).ReturnsAsync(new List<Subtitles>
        {
            new() { FileName = "Show.S01E01.en", Language = "en" },
            new() { FileName = "Show.S01E01.ro", Language = "ro" },
            new() { FileName = "Show.S01E02.en", Language = "en" }
        });
        Mock<ISettingService> settingService = new();
        settingService
            .Setup(s => s.GetSettingAsJson<TargetLanguage>(SettingKeys.Translation.TargetLanguages))
            .ReturnsAsync(new List<TargetLanguage> { new() { Name = "Romanian", Code = "ro" } });
        ShowCoverageService service = new(context, subtitleService.Object, settingService.Object);

        List<ShowCoverage> result = await service.GetCoverage([show.Id]);

        ShowCoverage coverage = Assert.Single(result);
        Assert.Equal(3, coverage.TotalEpisodes);
        Assert.Equal(1, Assert.Single(coverage.Languages).Covered);
        Assert.Equal(1, Assert.Single(Assert.Single(coverage.Seasons).Languages).Covered);
        subtitleService.Verify(s => s.GetAllSubtitles(It.IsAny<string>()), Times.Once);
    }
}
