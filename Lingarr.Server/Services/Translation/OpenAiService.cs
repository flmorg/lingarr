using Lingarr.Core.Configuration;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Services.Translation.Base;

namespace Lingarr.Server.Services.Translation;

public class OpenAiService : OpenAiCompatibleService
{
    public OpenAiService(
        ISettingService settings,
        ILogger<OpenAiService> logger,
        LanguageCodeService languageCodeService,
        IRequestTemplateService requestTemplateService,
        HttpClient? httpClient = null)
        : base(settings, logger, languageCodeService, requestTemplateService, httpClient ?? new HttpClient())
    {
    }

    protected override string ProviderName => "OpenAI";
    protected override string Endpoint => "https://api.openai.com/v1";
    protected override string ModelSettingKey => SettingKeys.Translation.OpenAi.Model;
    protected override string ApiKeySettingKey => SettingKeys.Translation.OpenAi.ApiKey;
    protected override string RequestTemplateSettingKey => SettingKeys.Translation.OpenAi.RequestTemplate;
}
