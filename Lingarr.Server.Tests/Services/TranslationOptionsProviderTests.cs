using System.Collections.Generic;
using System.Threading.Tasks;
using Lingarr.Core.Configuration;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Models;
using Lingarr.Server.Services;
using Moq;
using Xunit;

namespace Lingarr.Server.Tests.Services;

public class TranslationOptionsProviderTests
{
    private static TranslationOptionsProvider CreateProvider(Dictionary<string, string> settings)
    {
        Mock<ISettingService> settingService = new();
        settingService
            .Setup(service => service.GetSettings(It.IsAny<IEnumerable<string>>()))
            .ReturnsAsync(settings);
        return new TranslationOptionsProvider(settingService.Object);
    }

    [Fact]
    public async Task GetOptions_WithNoSettings_UsesDefaults()
    {
        TranslationOptions options = await CreateProvider(new Dictionary<string, string>()).GetOptions();

        Assert.False(options.UseBatchTranslation);
        Assert.Equal(10000, options.MaxBatchSize);
        Assert.False(options.StripSubtitleFormatting);
        Assert.False(options.PreserveLineBreaks);
        Assert.Equal(0, options.AiContextBefore);
        Assert.Equal(0, options.AiContextAfter);
        Assert.False(options.AiContextUseTranslated);
        Assert.False(options.FixOverlappingSubtitles);
        Assert.False(options.AddTranslatorInfo);
        Assert.True(options.RemoveLanguageTag);
        Assert.False(options.UseSubtitleTagging);
        Assert.Equal(string.Empty, options.SubtitleTag);
        Assert.Equal(string.Empty, options.SubtitleOutputPattern);
        Assert.False(options.AutoHealUntranslatedLines);
        Assert.False(options.ProofreadAfterTranslation);
        Assert.True(options.ValidateSubtitles);
        Assert.Equal(2 * 1024 * 1024, options.Validation.MaxFileSizeBytes);
        Assert.Equal(500, options.Validation.MaxSubtitleLength);
        Assert.Equal(2, options.Validation.MinSubtitleLength);
        Assert.Equal(500, options.Validation.MinDurationMs);
        Assert.Equal(10, options.Validation.MaxDurationSecs);
    }

    [Fact]
    public async Task GetOptions_WithValidValues_ParsesThem()
    {
        TranslationOptions options = await CreateProvider(new Dictionary<string, string>
        {
            { SettingKeys.Translation.UseBatchTranslation, "true" },
            { SettingKeys.Translation.MaxBatchSize, "250" },
            { SettingKeys.Translation.StripSubtitleFormatting, "true" },
            { SettingKeys.Translation.PreserveLineBreaks, "true" },
            { SettingKeys.Translation.AiContextBefore, "3" },
            { SettingKeys.Translation.AiContextAfter, "4" },
            { SettingKeys.Translation.AiContextUseTranslated, "true" },
            { SettingKeys.Translation.FixOverlappingSubtitles, "true" },
            { SettingKeys.Translation.AddTranslatorInfo, "true" },
            { SettingKeys.Translation.RemoveLanguageTag, "false" },
            { SettingKeys.Translation.UseSubtitleTagging, "true" },
            { SettingKeys.Translation.SubtitleTag, "lingarr" },
            { SettingKeys.Translation.SubtitleOutputPattern, "{name}.{lang}" },
            { SettingKeys.Translation.AutoHealUntranslatedLines, "true" },
            { SettingKeys.Translation.ProofreadAfterTranslation, "true" },
            { SettingKeys.SubtitleValidation.ValidateSubtitles, "false" },
            { SettingKeys.SubtitleValidation.MaxFileSizeBytes, "1000" },
            { SettingKeys.SubtitleValidation.MaxSubtitleLength, "100" },
            { SettingKeys.SubtitleValidation.MinSubtitleLength, "5" },
            { SettingKeys.SubtitleValidation.MinDurationMs, "250.5" },
            { SettingKeys.SubtitleValidation.MaxDurationSecs, "7" }
        }).GetOptions();

        Assert.True(options.UseBatchTranslation);
        Assert.Equal(250, options.MaxBatchSize);
        Assert.True(options.StripSubtitleFormatting);
        Assert.True(options.PreserveLineBreaks);
        Assert.Equal(3, options.AiContextBefore);
        Assert.Equal(4, options.AiContextAfter);
        Assert.True(options.AiContextUseTranslated);
        Assert.True(options.FixOverlappingSubtitles);
        Assert.True(options.AddTranslatorInfo);
        Assert.False(options.RemoveLanguageTag);
        Assert.True(options.UseSubtitleTagging);
        Assert.Equal("lingarr", options.SubtitleTag);
        Assert.Equal("{name}.{lang}", options.SubtitleOutputPattern);
        Assert.True(options.AutoHealUntranslatedLines);
        Assert.True(options.ProofreadAfterTranslation);
        Assert.False(options.ValidateSubtitles);
        Assert.Equal(1000, options.Validation.MaxFileSizeBytes);
        Assert.Equal(100, options.Validation.MaxSubtitleLength);
        Assert.Equal(5, options.Validation.MinSubtitleLength);
        Assert.Equal(250.5, options.Validation.MinDurationMs);
        Assert.Equal(7, options.Validation.MaxDurationSecs);
        Assert.True(options.Validation.StripSubtitleFormatting);
    }

    [Fact]
    public async Task GetOptions_WithUnparseableNumbers_FallsBackToDefaults()
    {
        TranslationOptions options = await CreateProvider(new Dictionary<string, string>
        {
            { SettingKeys.Translation.MaxBatchSize, "many" },
            { SettingKeys.Translation.AiContextBefore, "" },
            { SettingKeys.Translation.AiContextAfter, "x" },
            { SettingKeys.SubtitleValidation.MaxFileSizeBytes, "big" },
            { SettingKeys.SubtitleValidation.MinDurationMs, "fast" }
        }).GetOptions();

        Assert.Equal(10000, options.MaxBatchSize);
        Assert.Equal(0, options.AiContextBefore);
        Assert.Equal(0, options.AiContextAfter);
        Assert.Equal(2 * 1024 * 1024, options.Validation.MaxFileSizeBytes);
        Assert.Equal(500, options.Validation.MinDurationMs);
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("True", false)]
    [InlineData("false", false)]
    [InlineData("1", false)]
    public async Task GetOptions_EqualsTrueFlags_AreTrueOnlyForLowercaseTrue(string value, bool expected)
    {
        TranslationOptions options = await CreateProvider(new Dictionary<string, string>
        {
            { SettingKeys.Translation.UseBatchTranslation, value },
            { SettingKeys.Translation.ProofreadAfterTranslation, value }
        }).GetOptions();

        Assert.Equal(expected, options.UseBatchTranslation);
        Assert.Equal(expected, options.ProofreadAfterTranslation);
    }

    [Theory]
    [InlineData("false", false)]
    [InlineData("true", true)]
    [InlineData("False", true)]
    [InlineData("", true)]
    public async Task GetOptions_NotFalseFlags_AreTrueUnlessLowercaseFalse(string value, bool expected)
    {
        TranslationOptions options = await CreateProvider(new Dictionary<string, string>
        {
            { SettingKeys.Translation.RemoveLanguageTag, value },
            { SettingKeys.SubtitleValidation.ValidateSubtitles, value }
        }).GetOptions();

        Assert.Equal(expected, options.RemoveLanguageTag);
        Assert.Equal(expected, options.ValidateSubtitles);
    }
}
