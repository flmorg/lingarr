namespace Lingarr.Contracts.Translation;

public interface IStructuredCompletionService
{
    Task<Dictionary<int, string>> CompleteLinesAsync(
        string systemPrompt,
        string userMessage,
        string sourceLanguage,
        string targetLanguage,
        CancellationToken cancellationToken);
}
