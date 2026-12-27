using System;
using System.Collections.Generic;
using System.IO;
using Lingarr.Server.Services.Proofread;
using WeCantSpell.Hunspell;
using Xunit;

namespace Lingarr.Server.Tests.Services.Proofread;

public class SpellCheckerTests
{
    private static readonly string DictionaryDirectory = Path.Combine(AppContext.BaseDirectory, "Services", "Proofread", "Dictionaries");

    private readonly SpellChecker _spellChecker = SpellChecker.Load(DictionaryDirectory, "ro", "ramen, oppa");

    [Fact]
    public void FlagLine_RejectsInventedWord()
    {
        List<string> rejected = _spellChecker.FlagLine("Noi ne prefăcăm.", "We pretend.");

        Assert.Equal(["prefăcăm"], rejected);
    }

    [Fact]
    public void FlagLine_AcceptsOnlyRealWordsFromFrequencyList()
    {
        WordList dictionary = WordList.CreateFromWords(["ușa", "vreau"]);
        SpellChecker spellChecker = new(dictionary, [], ["tăiţei", "usa", "chicken"]);

        Assert.Empty(spellChecker.FlagLine("vreau tăiței", "I want noodles"));
        Assert.Equal(["usa"], spellChecker.FlagLine("vreau usa", "I want the door"));
        Assert.Equal(["chicken"], spellChecker.FlagLine("vreau chicken", "I want chicken"));
        Assert.Equal(["ultimamente"], spellChecker.FlagLine("vreau ultimamente", "I want lately"));
    }

    [Fact]
    public void FlagLine_RejectsNonLatinWord()
    {
        List<string> rejected = _spellChecker.FlagLine("E prietena mea 女朋友.", "She is my girlfriend.");

        Assert.Equal(["女朋友"], rejected);
    }

    [Fact]
    public void FlagLine_AcceptsAllowedWordsNamesAndClitics()
    {
        Assert.Empty(_spellChecker.FlagLine("Ramenul e bine.", "The ramen is good."));
        Assert.Empty(_spellChecker.FlagLine("Mulțumesc, Jae-hyun oppa.", "Thank you, Jae-hyun."));
        Assert.Empty(_spellChecker.FlagLine("Nu-i bine.", "It is not good."));
    }

    [Fact]
    public void Candidates_ContainsDictionaryWordWithSwappedVowels()
    {
        Assert.Contains("prefacem", _spellChecker.Candidates("prefăcăm"));
        Assert.Contains("mulțumesc", _spellChecker.Candidates("Mulțumesi"));
        Assert.Equal("ușa", _spellChecker.Candidates("usa")[0]);
        Assert.DoesNotContain("Florescu", _spellChecker.Candidates("florescu"));
    }

    [Fact]
    public void SameStructure_DetectsDroppedBracket()
    {
        Assert.True(SpellChecker.SameStructure("[gemete]\nNu.", "[groans]\nNo."));
        Assert.False(SpellChecker.SameStructure("[gemete\nNu.", "[groans]\nNo."));
    }

    [Fact]
    public void Load_ThrowsWhenDictionaryIsMissing()
    {
        Assert.Throws<FileNotFoundException>(() => SpellChecker.Load(DictionaryDirectory, "de", string.Empty));
    }
}
