using System.Collections.Concurrent;

namespace Lingarr.Server.Services.Subtitle;

public static class SubtitleFileLock
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Locks = new();

    public static async Task<IDisposable> Acquire(string path, CancellationToken cancellationToken = default)
    {
        SemaphoreSlim semaphore = Locks.GetOrAdd(Path.GetFullPath(path), _ => new SemaphoreSlim(1, 1));
        await semaphore.WaitAsync(cancellationToken);
        return new Releaser(semaphore);
    }

    public static async Task<IDisposable?> TryAcquire(string path, TimeSpan timeout)
    {
        SemaphoreSlim semaphore = Locks.GetOrAdd(Path.GetFullPath(path), _ => new SemaphoreSlim(1, 1));
        if (!await semaphore.WaitAsync(timeout))
        {
            return null;
        }

        return new Releaser(semaphore);
    }

    private sealed class Releaser : IDisposable
    {
        private SemaphoreSlim? _semaphore;

        public Releaser(SemaphoreSlim semaphore)
        {
            _semaphore = semaphore;
        }

        public void Dispose()
        {
            Interlocked.Exchange(ref _semaphore, null)?.Release();
        }
    }
}
