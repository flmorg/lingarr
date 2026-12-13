using Lingarr.Core.Configuration;
using Lingarr.Server.Interfaces.Services;
using Lingarr.Server.Services.Translation.Base;

namespace Lingarr.Server.Services.Translation;

public class XAiService : OpenAiCompatibleService
{
    public XAiService(
        ISettingService settings,
        HttpClient httpClient,
        ILogger<XAiService> logger,
        LanguageCodeService languageCodeService,
        IRequestTemplateService requestTemplateService)
        : base(settings, logger, languageCodeService, requestTemplateService, httpClient)
    {
    }

    protected override string ProviderName => "xAI";
    protected override string Endpoint => "https://api.x.ai/v1";
    protected override string ModelSettingKey => SettingKeys.Translation.XAi.Model;
    protected override string ApiKeySettingKey => SettingKeys.Translation.XAi.ApiKey;
    protected override string RequestTemplateSettingKey => SettingKeys.Translation.XAi.RequestTemplate;
    protected override bool StrictJsonSchema => true;
}
