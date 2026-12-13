using System.Collections.Generic;
using Lingarr.Server.Models;
using Lingarr.Server.Services.Translation.Base;
using Xunit;

namespace Lingarr.Server.Tests.Services;

public class PromptAssemblerTests
{
    private static readonly Dictionary<string, string> Replacements = new()
    {
        ["targetLanguage"] = "Romanian"
    };

    [Fact]
    public void BuildSystemPrompt_WithoutContext_ReplacesPlaceholdersOnly()
    {
        string result = PromptAssembler.BuildSystemPrompt("Translate to {targetLanguage}.", null, Replacements);

        Assert.Equal("Translate to Romanian.", result);
    }

    [Fact]
    public void BuildSystemPrompt_GlossaryWithoutPlaceholder_AppendsBlock()
    {
        MediaPromptContext context = new() { Glossary = " oppa = oppa \n\nKim Tae-yang = Kim Tae-yang\n" };

        string result = PromptAssembler.BuildSystemPrompt("Translate to {targetLanguage}.", context, Replacements);

        Assert.Equal(
            "Translate to Romanian.\n\nUse these fixed translations:\noppa = oppa\nKim Tae-yang = Kim Tae-yang",
            result);
    }

    [Fact]
    public void BuildSystemPrompt_GlossaryWithPlaceholder_ReplacesWithoutAppending()
    {
        MediaPromptContext context = new() { Glossary = "oppa = oppa" };

        string result = PromptAssembler.BuildSystemPrompt("Terms:\n{glossary}\nTo {targetLanguage}.", context, Replacements);

        Assert.Equal("Terms:\noppa = oppa\nTo Romanian.", result);
    }

    [Fact]
    public void BuildSystemPrompt_EmptyGlossaryWithPlaceholder_ReplacesWithEmptyText()
    {
        MediaPromptContext context = new() { Glossary = "   " };

        string result = PromptAssembler.BuildSystemPrompt("A{glossary}B", context, Replacements);

        Assert.Equal("AB", result);
    }

    [Fact]
    public void BuildSystemPrompt_PromptOverride_ReplacesConfiguredPromptAndKeepsPlaceholders()
    {
        MediaPromptContext context = new() { PromptOverride = "Drama to {targetLanguage}." };

        string result = PromptAssembler.BuildSystemPrompt("Default prompt", context, Replacements);

        Assert.Equal("Drama to Romanian.", result);
    }

    [Fact]
    public void BuildSystemPrompt_PromptOverrideAndGlossary_AppendsGlossaryToOverride()
    {
        MediaPromptContext context = new() { PromptOverride = "Drama.", Glossary = "a = b" };

        string result = PromptAssembler.BuildSystemPrompt("Default prompt", context, Replacements);

        Assert.Equal("Drama.\n\nUse these fixed translations:\na = b", result);
    }

    [Fact]
    public void BuildSystemPrompt_BlankOverride_FallsBackToConfiguredPrompt()
    {
        MediaPromptContext context = new() { PromptOverride = "  " };

        string result = PromptAssembler.BuildSystemPrompt("Default prompt", context, Replacements);

        Assert.Equal("Default prompt", result);
    }
}
