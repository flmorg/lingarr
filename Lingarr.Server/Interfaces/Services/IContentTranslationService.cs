using Lingarr.Server.Models.Batch.Response;
using Lingarr.Server.Models.FileSystem;

namespace Lingarr.Server.Interfaces.Services;

public interface IContentTranslationService
{
    /// <summary>
    /// Translate subtitle content without using jobs, Used for other Apps API Intergration (ex. Bazarr).
    /// </summary>
    /// <param name="translateAbleContent">The translation to translate</param>
    /// <returns>The translated lines, or null for an active duplicate.</returns>
    Task<BatchTranslatedLine[]?> TranslateContentAsync(
        TranslateAbleSubtitleContent translateAbleContent);
}
