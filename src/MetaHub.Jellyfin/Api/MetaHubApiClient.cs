using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using MetaHub.Jellyfin.Configuration;
using MetaHub.Domain.Enums;

namespace MetaHub.Jellyfin.Api;

/// <summary>
/// Thin client for the MetaHub API. All Jellyfin providers go through here so the plugin only
/// ever talks to the user's MetaHub instance (central caching), never external services.
/// </summary>
public class MetaHubApiClient
{
    private readonly IHttpClientFactory _httpClientFactory;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly PluginConfiguration _config;

    public MetaHubApiClient(IHttpClientFactory httpClientFactory, PluginConfiguration config)
    {
        _httpClientFactory = httpClientFactory;
        _config = config;
    }

    private HttpClient CreateClient()
    {
        var client = _httpClientFactory.CreateClient(nameof(MetaHubApiClient));
        client.Timeout = TimeSpan.FromSeconds(Math.Max(1, _config.RequestTimeoutSeconds));
        if (!string.IsNullOrWhiteSpace(_config.ApiKey))
            client.DefaultRequestHeaders.TryAddWithoutValidation("X-Api-Key", _config.ApiKey);
        return client;
    }

    private string BaseUrl => _config.ApiBaseUrl.TrimEnd('/');

    /// <summary>Resolves a work by an external id (e.g. source="tmdb"), with optional language.</summary>
    public Task<WorkDto?> LookupAsync(string source, string id, string? lang, CancellationToken ct)
    {
        var url = $"{BaseUrl}/api/lookup?source={Uri.EscapeDataString(source)}&id={Uri.EscapeDataString(id)}";
        if (!string.IsNullOrWhiteSpace(lang))
            url += $"&lang={Uri.EscapeDataString(lang)}";
        return GetAsync<WorkDto>(url, ct);
    }

    public Task<WorkDto?> GetWorkAsync(Guid id, CancellationToken ct)
        => GetAsync<WorkDto>($"{BaseUrl}/api/work/{id}", ct);

    public async Task<IReadOnlyList<EpisodeDto>> GetEpisodesAsync(Guid workId, CancellationToken ct)
        => await GetAsync<EpisodeDto[]>($"{BaseUrl}/api/series/{workId}/episodes", ct).ConfigureAwait(false) ?? [];

    public async Task<IReadOnlyList<ImageDto>> GetImagesAsync(Guid workId, CancellationToken ct)
        => await GetAsync<ImageDto[]>($"{BaseUrl}/api/work/{workId}/images", ct).ConfigureAwait(false) ?? [];

    private async Task<T?> GetAsync<T>(string url, CancellationToken ct) where T : class
    {
        ct.ThrowIfCancellationRequested();
        using var client = CreateClient();
        try
        {
            using var response = await client.GetAsync(url, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return null;
            return await response.Content.ReadFromJsonAsync<T>(JsonOptions, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException or UriFormatException
                                   || ex is OperationCanceledException && !ct.IsCancellationRequested)
        {
            return null;
        }
    }
}

// The standalone API serializes enums as numbers. Other deployments may use names.
internal sealed class EnumNameConverter<T> : JsonConverter<string> where T : struct, Enum
{
    public override string Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
            return reader.GetString()!;
        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var value)
            && Enum.GetName(typeof(T), value) is { } name)
            return name;
        throw new JsonException($"Invalid {typeof(T).Name} value.");
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
        => writer.WriteStringValue(value);
}

public class WorkDto
{
    public Guid Id { get; set; }
    [JsonConverter(typeof(EnumNameConverter<MediaType>))]
    public string MediaType { get; set; } = string.Empty;
    public string CanonicalTitle { get; set; } = string.Empty;
    public string? OriginalTitle { get; set; }
    public int? ReleaseYear { get; set; }
    public string? Overview { get; set; }
    [JsonConverter(typeof(EnumNameConverter<WorkStatus>))]
    public string Status { get; set; } = string.Empty;
    public List<string> Genres { get; set; } = new();
    public List<string> Studios { get; set; } = new();
    public List<ExternalIdDto> ExternalIds { get; set; } = new();
    public List<PersonDto> People { get; set; } = new();
}

/// <summary>A cast/crew member of a work (actor, voice actor, director, author, …).</summary>
public class PersonDto
{
    public string Name { get; set; } = string.Empty;
    /// <summary>MetaHub CreditRole name, e.g. "Actor", "VoiceActor", "Director".</summary>
    public string Role { get; set; } = string.Empty;
    public string? Character { get; set; }
    public string? ImageUrl { get; set; }
    public int Order { get; set; }
}

public class ExternalIdDto
{
    public string Source { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
}

public class ImageDto
{
    public string Type { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string? Lang { get; set; }
    public int? Width { get; set; }
    public int? Height { get; set; }
    public string? Source { get; set; }
    public double Score { get; set; }
}
