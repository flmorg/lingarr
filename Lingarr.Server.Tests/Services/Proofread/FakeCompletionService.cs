using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Lingarr.Contracts.Translation;

namespace Lingarr.Server.Tests.Services.Proofread;

public class FakeCompletionService : IStructuredCompletionService
{
    private readonly Queue<Dictionary<int, string>> _responses;

    public FakeCompletionService(params Dictionary<int, string>[] responses)
    {
        _responses = new Queue<Dictionary<int, string>>(responses);
    }

    public List<string> Prompts { get; } = [];

    public Task<Dictionary<int, string>> CompleteLinesAsync(
        string systemPrompt,
        string userMessage,
        string sourceLanguage,
        string targetLanguage,
        CancellationToken cancellationToken)
    {
        Prompts.Add(systemPrompt);
        return Task.FromResult(_responses.Count > 0 ? _responses.Dequeue() : new Dictionary<int, string>());
    }
}
