using Lingarr.Core.Configuration;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Services.Translation.Base;

namespace Lingarr.Server.Services.Translation;

public class MistralService : OpenAiCompatibleService
{
    public MistralService(
        ISettingService settings,
        HttpClient httpClient,
        ILogger<MistralService> logger,
        LanguageCodeService languageCodeService,
        IRequestTemplateService requestTemplateService)
        : base(settings, logger, languageCodeService, requestTemplateService, httpClient)
    {
    }

    protected override string ProviderName => "Mistral";
    protected override string Endpoint => "https://api.mistral.ai/v1";
    protected override string ModelSettingKey => SettingKeys.Translation.Mistral.Model;
    protected override string ApiKeySettingKey => SettingKeys.Translation.Mistral.ApiKey;
    protected override string RequestTemplateSettingKey => SettingKeys.Translation.Mistral.RequestTemplate;
    protected override bool StrictJsonSchema => true;
}
