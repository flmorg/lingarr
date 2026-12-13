using Lingarr.Server.Models;

namespace Lingarr.Server.Interfaces.Services;

public interface ITranslationOptionsProvider
{
    Task<TranslationOptions> GetOptions();
}
