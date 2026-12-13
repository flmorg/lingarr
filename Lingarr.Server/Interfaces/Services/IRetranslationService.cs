namespace Lingarr.Server.Interfaces.Services;

public interface IRetranslationService
{
    /// <summary>
    /// Queues a job that translates the given positions of a completed translation request again.
    /// </summary>
    /// <param name="id">The translation request id</param>
    /// <param name="positions">The subtitle positions to translate again</param>
    /// <param name="queueProofread">Whether a proofread is queued when the job finishes</param>
    /// <returns>A message describing the queued job, or null when the request does not allow it</returns>
    Task<string?> Queue(int id, List<int> positions, bool queueProofread = false);

    /// <summary>
    /// Queues a re-translate job for the lines whose target equals their source.
    /// </summary>
    /// <param name="id">The translation request id</param>
    /// <param name="queueProofread">Whether a proofread is queued when the job finishes</param>
    /// <returns>True when a job was queued</returns>
    Task<bool> QueueUntranslated(int id, bool queueProofread);
}
