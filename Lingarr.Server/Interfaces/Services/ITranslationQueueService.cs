using Lingarr.Core.Entities;
using Lingarr.Server.Models.TranslationRequests;

namespace Lingarr.Server.Interfaces.Services;

public interface ITranslationQueueService
{
    /// <summary>
    /// Reports whether new translation jobs are held back instead of started.
    /// </summary>
    Task<bool> IsPaused();

    /// <summary>
    /// Pauses or resumes the translation queue. Running jobs finish. Resuming starts deferred jobs at once.
    /// </summary>
    /// <param name="paused">True to hold back new jobs</param>
    Task SetPaused(bool paused);

    /// <summary>
    /// Replaces the job of a request with a scheduled job that checks the pause state again later.
    /// The request stays Pending and no worker is held while it waits.
    /// </summary>
    /// <param name="translationRequest">The request whose job must wait</param>
    Task Defer(TranslationRequest translationRequest);

    /// <summary>
    /// Summarizes the queue: counts, recent throughput, estimated time left and pause state.
    /// </summary>
    Task<TranslationQueueStatus> GetStatus();
}
