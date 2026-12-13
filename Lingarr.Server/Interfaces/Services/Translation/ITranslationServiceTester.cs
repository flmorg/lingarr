using Lingarr.Server.Models.Api;

namespace Lingarr.Server.Interfaces.Services.Translation;

/// <summary>
/// Runs a test translation with a single translation service instance.
/// </summary>
public interface ITranslationServiceTester
{
    /// <summary>
    /// Translates a sample line from the first source language to the first target language with only the given
    /// instance. Returns null when the instance does not exist. Failures are reported in the result.
    /// </summary>
    Task<TranslationServiceTestResponse?> Test(int id, CancellationToken cancellationToken);
}
