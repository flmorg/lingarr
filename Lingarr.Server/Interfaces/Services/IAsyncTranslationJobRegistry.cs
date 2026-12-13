namespace Lingarr.Server.Interfaces.Services;

public interface IAsyncTranslationJobRegistry
{
    bool TryAdd(int translationRequestId, CancellationTokenSource cancellationTokenSource);

    void Remove(int translationRequestId);

    Task<bool> CancelAsync(int translationRequestId);
}
