using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Lingarr.Server.Models;
using Lingarr.Server.Services.Proofread;
using Xunit;

namespace Lingarr.Server.Tests.Services.Proofread;

public class DictionaryProofreaderTests
{
    private static readonly string DictionaryDirectory = Path.Combine(AppContext.BaseDirectory, "Services", "Proofread", "Dictionaries");

    private readonly SpellChecker _spellChecker = SpellChecker.Load(DictionaryDirectory, "ro", string.Empty);

    [Fact]
    public async Task Proofread_AppliesFixAndSkipsCleanLines()
    {
        List<string> translated = ["Mulțumesc.", "Noi ne prefăcăm."];
        List<string> source = ["Thank you.", "We pretend."];
        FakeCompletionService completion = new(new Dictionary<int, string> { [2] = "Noi ne prefacem." });

        DictionaryProofreadResult result = await new DictionaryProofreader(_spellChecker, completion)
            .Proofread(translated, source, "en", "ro", CancellationToken.None);

        Assert.Equal(["Mulțumesc.", "Noi ne prefacem."], translated);
        Assert.Equal(1, result.Flagged);
        Assert.Empty(result.Remaining);
        Assert.Single(completion.Prompts);
    }

    [Fact]
    public async Task Proofread_RejectsBrokenStructureThenRetranslates()
    {
        List<string> translated = ["[ușa]\nNoi ne prefăcăm."];
        List<string> source = ["[door]\nWe pretend."];
        Dictionary<int, string> broken = new() { [1] = "[ușa\nNoi ne prefacem." };
        FakeCompletionService completion = new(broken, broken, broken,
            new Dictionary<int, string> { [1] = "[ușa]\nNoi ne prefacem." });

        List<int> progress = [];

        DictionaryProofreadResult result = await new DictionaryProofreader(_spellChecker, completion)
            .Proofread(translated, source, "en", "ro", CancellationToken.None, value =>
            {
                progress.Add(value);
                return Task.CompletedTask;
            });

        Assert.Equal(["[ușa]\nNoi ne prefacem."], translated);
        Assert.Empty(result.Remaining);
        Assert.Equal(4, completion.Prompts.Count);
        Assert.Equal([20, 40, 60, 80], progress);
    }

    [Fact]
    public async Task Proofread_ReportsLinesLeftFlagged()
    {
        List<string> translated = ["Noi ne prefăcăm."];
        List<string> source = ["We pretend."];

        DictionaryProofreadResult result = await new DictionaryProofreader(_spellChecker, new FakeCompletionService())
            .Proofread(translated, source, "en", "ro", CancellationToken.None);

        Assert.Equal(["Noi ne prefăcăm."], translated);
        Assert.Equal(["prefăcăm"], result.Remaining[0]);
    }
}
