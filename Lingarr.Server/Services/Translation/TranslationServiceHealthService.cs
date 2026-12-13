using System.Net.Http.Headers;
using System.Text.Json;
using Lingarr.Core.Configuration;
using Lingarr.Core.Entities;
using Lingarr.Server.Interfaces.Services.Translation;
using Lingarr.Server.Models.Api;
using Microsoft.Extensions.Caching.Memory;

namespace Lingarr.Server.Services.Translation;

public class TranslationServiceHealthService : ITranslationServiceHealthService
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(3);

    private readonly ITranslationServiceInstanceService _instanceService;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IMemoryCache _cache;
    private readonly ILogger<TranslationServiceHealthService> _logger;

    public TranslationServiceHealthService(
        ITranslationServiceInstanceService instanceService,
        IHttpClientFactory httpClientFactory,
        IMemoryCache cache,
        ILogger<TranslationServiceHealthService> logger)
    {
        _instanceService = instanceService;
        _httpClientFactory = httpClientFactory;
        _cache = cache;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DashboardServiceState>> GetStates(CancellationToken cancellationToken)
    {
        List<TranslationServiceInstance> instances;
        try
        {
            instances = await _instanceService.GetInstances();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Failed to load translation services for the health check.");
            return [];
        }

        DashboardServiceState[] states = await Task.WhenAll(
            instances.Select(instance => GetState(instance, cancellationToken)));
        return states;
    }

    /// <summary>
    /// Builds the URL of the model list for an OpenAI compatible endpoint such as a chat completions URL.
    /// Returns null when the endpoint is not an absolute http or https URL.
    /// </summary>
    public static string? ResolveModelsUrl(string? endpoint)
    {
        if (!Uri.TryCreate(endpoint?.Trim(), UriKind.Absolute, out Uri? uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return null;
        }

        string[] segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        int versionIndex = Array.FindIndex(segments, segment =>
            segment.Equals("v1", StringComparison.OrdinalIgnoreCase));
        string prefix = versionIndex >= 0
            ? "/" + string.Join('/', segments.Take(versionIndex + 1))
            : "/v1";
        return $"{uri.GetLeftPart(UriPartial.Authority)}{prefix}/models";
    }

    /// <summary>
    /// Reads a model list response and reports whether the model is listed and, when the entry carries a boolean
    /// "loaded" field, whether it is loaded. Both are null when the response has no model list.
    /// </summary>
    public static (bool? Listed, bool? Loaded) ParseModelStatus(string json, string? model)
    {
        if (string.IsNullOrWhiteSpace(model))
        {
            return (null, null);
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("data", out JsonElement data) ||
                data.ValueKind != JsonValueKind.Array)
            {
                return (null, null);
            }

            foreach (JsonElement entry in data.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object ||
                    !entry.TryGetProperty("id", out JsonElement id) ||
                    !string.Equals(id.GetString(), model, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                bool? loaded = entry.TryGetProperty("loaded", out JsonElement loadedValue) &&
                               loadedValue.ValueKind is JsonValueKind.True or JsonValueKind.False
                    ? loadedValue.GetBoolean()
                    : null;
                return (true, loaded);
            }

            return (false, null);
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }

    private async Task<DashboardServiceState> GetState(
        TranslationServiceInstance instance,
        CancellationToken cancellationToken)
    {
        try
        {
            Dictionary<string, string> settings =
                await _instanceService.GetInstanceSettings(instance.Id) ?? new Dictionary<string, string>();
            Probe? probe = BuildProbe(instance.Provider, settings);
            string cacheKey = $"service-state:{instance.Id}:{instance.Name}:{probe?.Url}:{probe?.Model}";
            if (_cache.TryGetValue(cacheKey, out DashboardServiceState? cached) && cached is not null)
            {
                return cached;
            }

            DashboardServiceState state = probe is null
                ? CreateState(instance, null, null, null, null, null)
                : await Check(instance, probe, cancellationToken);
            _cache.Set(cacheKey, state, CacheDuration);
            return state;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Health check of translation service {Name} failed.", instance.Name);
            return CreateState(instance, false, null, null, null, exception.Message);
        }
    }

    private async Task<DashboardServiceState> Check(
        TranslationServiceInstance instance,
        Probe probe,
        CancellationToken cancellationToken)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(CheckTimeout);
        try
        {
            using HttpClient client = _httpClientFactory.CreateClient();
            using HttpRequestMessage request = new(HttpMethod.Get, probe.Url);
            if (!string.IsNullOrEmpty(probe.ApiKey))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", probe.ApiKey);
            }

            using HttpResponseMessage response = await client.SendAsync(request, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                return CreateState(instance, false, probe.Model, null, null, $"HTTP {(int)response.StatusCode}");
            }

            if (!probe.ListsModels)
            {
                return CreateState(instance, true, probe.Model, null, null, null);
            }

            string body = await response.Content.ReadAsStringAsync(timeout.Token);
            (bool? listed, bool? loaded) = ParseModelStatus(body, probe.Model);
            return CreateState(instance, true, probe.Model, listed, loaded, null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return CreateState(instance, false, probe.Model, null, null, "Timed out after 3 seconds");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return CreateState(instance, false, probe.Model, null, null, exception.Message);
        }
    }

    private static DashboardServiceState CreateState(
        TranslationServiceInstance instance,
        bool? reachable,
        string? model,
        bool? modelListed,
        bool? modelLoaded,
        string? error)
    {
        return new DashboardServiceState
        {
            Id = instance.Id,
            Name = instance.Name,
            Provider = instance.Provider,
            Reachable = reachable,
            Model = string.IsNullOrEmpty(model) ? null : model,
            ModelListed = modelListed,
            ModelLoaded = modelLoaded,
            Error = error
        };
    }

    private static Probe? BuildProbe(string provider, Dictionary<string, string> settings)
    {
        string Get(string key) => settings.GetValueOrDefault(key) ?? string.Empty;

        switch (provider.ToLowerInvariant())
        {
            case "localai":
                string? localUrl = ResolveModelsUrl(Get(SettingKeys.Translation.LocalAi.Endpoint));
                return localUrl is null
                    ? null
                    : new Probe(localUrl, Get(SettingKeys.Translation.LocalAi.ApiKey),
                        Get(SettingKeys.Translation.LocalAi.Model), true);
            case "openai":
                return new Probe("https://api.openai.com/v1/models", Get(SettingKeys.Translation.OpenAi.ApiKey),
                    Get(SettingKeys.Translation.OpenAi.Model), true);
            case "mistral":
                return new Probe("https://api.mistral.ai/v1/models", Get(SettingKeys.Translation.Mistral.ApiKey),
                    Get(SettingKeys.Translation.Mistral.Model), true);
            case "xai":
                return new Probe("https://api.x.ai/v1/models", Get(SettingKeys.Translation.XAi.ApiKey),
                    Get(SettingKeys.Translation.XAi.Model), true);
            case "deepseek":
                return new Probe("https://api.deepseek.com/models", Get(SettingKeys.Translation.DeepSeek.ApiKey),
                    Get(SettingKeys.Translation.DeepSeek.Model), true);
            case "libretranslate":
                string libreUrl = Get(SettingKeys.Translation.LibreTranslate.Url).Trim().TrimEnd('/');
                return Uri.TryCreate(libreUrl, UriKind.Absolute, out _)
                    ? new Probe($"{libreUrl}/languages", null, null, false)
                    : null;
            default:
                return null;
        }
    }

    private sealed record Probe(string Url, string? ApiKey, string? Model, bool ListsModels);
}
