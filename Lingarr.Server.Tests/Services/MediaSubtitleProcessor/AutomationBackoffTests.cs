using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Lingarr.Core.Configuration;
using Lingarr.Core.Entities;
using Lingarr.Core.Enum;
using Lingarr.Server.Models;
using Lingarr.Server.Models.FileSystem;
using Moq;
using Xunit;

namespace Lingarr.Server.Tests.Services.MediaSubtitleProcessor;

public class AutomationBackoffTests : MediaSubtitleProcessorTestBase
{
    [Fact]
    public async Task ProcessMedia_WithMaxFailuresSinceSubtitleChanged_SkipsMedia()
    {
        string directory = Directory.CreateTempSubdirectory().FullName;
        try
        {
            Movie movie = await CreateTestMovie();
            string subtitlePath = SetupSubtitle(directory);
            File.SetLastWriteTimeUtc(subtitlePath, DateTime.UtcNow.AddHours(-1));
            await AddFailedRequests(movie, 3);

            bool result = await Processor.ProcessMedia(movie, MediaType.Movie);

            Assert.False(result);
            TranslationRequestServiceMock.Verify(
                s => s.CreateRequest(It.IsAny<TranslateAbleSubtitle>()), Times.Never);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task ProcessMedia_WithSubtitleChangedAfterFailures_CreatesRequest()
    {
        string directory = Directory.CreateTempSubdirectory().FullName;
        try
        {
            Movie movie = await CreateTestMovie();
            string subtitlePath = SetupSubtitle(directory);
            await AddFailedRequests(movie, 3);
            File.SetLastWriteTimeUtc(subtitlePath, DateTime.UtcNow.AddHours(1));

            bool result = await Processor.ProcessMedia(movie, MediaType.Movie);

            Assert.True(result);
            TranslationRequestServiceMock.Verify(
                s => s.CreateRequest(It.IsAny<TranslateAbleSubtitle>()), Times.Once);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private string SetupSubtitle(string directory)
    {
        string subtitlePath = Path.Combine(directory, "test.movie.en.srt");
        File.WriteAllText(subtitlePath, "stub");
        SubtitleServiceMock
            .Setup(s => s.GetSubtitles(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(new List<Subtitles>
            {
                new()
                {
                    Path = subtitlePath,
                    FileName = "test.movie.en",
                    Language = "en",
                    Caption = "",
                    Format = ".srt"
                }
            });
        SetupStandardSettings();
        SettingServiceMock
            .Setup(s => s.GetSetting(SettingKeys.Automation.MaxFailures))
            .ReturnsAsync("3");
        return subtitlePath;
    }

    private async Task AddFailedRequests(Movie movie, int count)
    {
        for (int i = 0; i < count; i++)
        {
            DbContext.TranslationRequests.Add(new TranslationRequest
            {
                MediaId = movie.Id,
                Title = "Test Movie",
                SourceLanguage = "en",
                TargetLanguage = "ro",
                SubtitleToTranslate = "x",
                MediaType = MediaType.Movie,
                Status = TranslationStatus.Failed
            });
        }

        await DbContext.SaveChangesAsync();
    }
}
