using System.Collections.Concurrent;
using Lingarr.Server.Interfaces.Services;

namespace Lingarr.Server.Services;

public class AsyncTranslationJobRegistry : IAsyncTranslationJobRegistry
{
    private static readonly ConcurrentDictionary<int, CancellationTokenSource> _asyncTranslationJobs = new();

    public bool TryAdd(int translationRequestId, CancellationTokenSource cancellationTokenSource)
    {
        return _asyncTranslationJobs.TryAdd(translationRequestId, cancellationTokenSource);
    }

    public void Remove(int translationRequestId)
    {
        _asyncTranslationJobs.TryRemove(translationRequestId, out _);
    }

    public async Task<bool> CancelAsync(int translationRequestId)
    {
        if (!_asyncTranslationJobs.TryGetValue(translationRequestId, out CancellationTokenSource? cancellationTokenSource))
        {
            return false;
        }

        await cancellationTokenSource.CancelAsync();
        return true;
    }
}
