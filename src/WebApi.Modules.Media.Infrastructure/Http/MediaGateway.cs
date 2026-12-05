using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.Media.Core.MediaAggregate;
using soft.square.net.WebApi.Modules.Media.UseCases;
using soft.square.net.WebApi.Modules.Media.UseCases.Media;

namespace soft.square.net.WebApi.Modules.Media.Infrastructure.Http;

/// <summary>
/// Calls Storage and Keywords through the gateway (<c>Media:ApiBaseUrl</c>), never in process, <b>as the caller</b>:
/// their access token and tenant, so Media only ever sees the files and concepts the caller may. Scoped: one per request.
/// </summary>
public sealed class MediaGateway(IHttpClientFactory clients, IHttpContextAccessor accessor, ITenantContext tenant, IOptions<MediaOptions> options)
{
    public const string ClientName = "media-gateway";

    public string? TenantId =>
        accessor.HttpContext?.Request.Headers[TenancyNames.Header].ToString() is { Length: > 0 } header ? header : tenant.TenantId;

    /// <summary>There is a caller's token to forward (a request, not a job).</summary>
    public bool HasCaller => accessor.HttpContext?.Request.Headers.Authorization.ToString() is { Length: > 0 };

    public HttpClient Client()
    {
        var http = clients.CreateClient(ClientName);
        http.BaseAddress = new Uri(options.Value.ApiBaseUrl.TrimEnd('/') + "/");
        if (accessor.HttpContext?.Request.Headers.Authorization.ToString() is { Length: > 0 } authorization)
            http.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", authorization);
        if (TenantId is { } tenantId) http.DefaultRequestHeaders.TryAddWithoutValidation(TenancyNames.Header, tenantId);
        return http;
    }

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal static bool Unreachable(Exception e, CancellationToken ct) =>
        e is HttpRequestException or JsonException or NotSupportedException || (e is TaskCanceledException && !ct.IsCancellationRequested);
}

/// <summary>Storage's <c>POST /api/storage/items/batch</c>: the files the caller can reach, with their rights.</summary>
public sealed class StorageFiles(MediaGateway gateway) : IStorageFiles
{
    public async Task<IReadOnlyList<StorageFile>> GetAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return [];
        try
        {
            using var response = await gateway.Client().PostAsJsonAsync("api/storage/items/batch", new { ids }, MediaGateway.Json, ct);
            // No Storage permission at all: the caller sees no files.
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound) return [];
            if (!response.IsSuccessStatusCode) throw new ModuleUnavailableException($"Storage answered {(int)response.StatusCode} {response.ReasonPhrase}.");
            var items = await response.Content.ReadFromJsonAsync<List<ItemWire>>(MediaGateway.Json, ct) ?? [];
            return [.. items.Select(i => new StorageFile(
                new FileFacts(i.Id, i.Name ?? "", i.ContentType, i.Size, i.ParentId, i.CreatedBy ?? "", i.CreatedAt),
                string.Equals(i.Kind, "File", StringComparison.OrdinalIgnoreCase), i.Rights)
            {
                FileVersion = i.CurrentVersion, Scan = i.Scan, PublicPath = i.PublicPath, ThumbnailUrl = i.ThumbnailUrl,
            })];
        }
        catch (Exception e) when (MediaGateway.Unreachable(e, ct))
        {
            throw new ModuleUnavailableException("Storage could not be reached.", e);
        }
    }

    /// <summary>What is read of Storage's <c>ItemDto</c>.</summary>
    public sealed record ItemWire(Guid Id, string? Kind, Guid? ParentId, string? Name, long Size, string? ContentType, DateTimeOffset CreatedAt, string? CreatedBy, int Rights,
        int CurrentVersion = 0, string? Scan = null, string? PublicPath = null, string? ThumbnailUrl = null);
}

/// <summary>
/// Keywords' <c>GET /api/keywords/concepts/lookup?ids=</c> (names in Arabic and in English) and
/// <c>GET /api/keywords/concepts?search=</c> (the concepts a query names). Without Keywords (or its permission) no
/// concept is known: describing with keywords is refused, and search matches texts only.
/// </summary>
public sealed class KeywordsConcepts(MediaGateway gateway, ILogger<KeywordsConcepts> log) : IConceptDirectory
{
    public async Task<IReadOnlyList<ConceptNames>> NamesAsync(IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return [];
        var query = string.Join("&", ids.Select(i => "ids=" + i.ToString(CultureInfo.InvariantCulture)));
        var ar = await LookupAsync($"api/keywords/concepts/lookup?{query}&language=ar", ct);
        var en = await LookupAsync($"api/keywords/concepts/lookup?{query}&language=en", ct);
        return [.. ids.Where(id => ar.ContainsKey(id) || en.ContainsKey(id))
            .Select(id => new ConceptNames(id, ar.GetValueOrDefault(id), en.GetValueOrDefault(id)))];
    }

    public async Task<IReadOnlyList<int>> MatchAsync(string query, int take, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(query) || take < 1) return [];
        try
        {
            using var response = await gateway.Client().GetAsync(
                $"api/keywords/concepts?search={Uri.EscapeDataString(query)}&pageSize={take.ToString(CultureInfo.InvariantCulture)}", ct);
            if (!response.IsSuccessStatusCode) return [];
            var page = await response.Content.ReadFromJsonAsync<PageWire>(MediaGateway.Json, ct);
            return [.. (page?.Items ?? []).Select(c => c.Id)];
        }
        catch (Exception e) when (MediaGateway.Unreachable(e, ct))
        {
            log.LogDebug(e, "Keywords did not answer a search");
            return [];
        }
    }

    private async Task<Dictionary<int, string?>> LookupAsync(string path, CancellationToken ct)
    {
        try
        {
            using var response = await gateway.Client().GetAsync(path, ct);
            if (!response.IsSuccessStatusCode)
            {
                log.LogDebug("Keywords answered {Status} for {Path}", (int)response.StatusCode, path);
                return [];
            }
            var concepts = await response.Content.ReadFromJsonAsync<List<ConceptWire>>(MediaGateway.Json, ct) ?? [];
            return concepts.GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.First().Name);
        }
        catch (Exception e) when (MediaGateway.Unreachable(e, ct))
        {
            throw new ModuleUnavailableException("Keywords could not be reached.", e);
        }
    }

    public sealed record ConceptWire(int Id, string? Name);

    public sealed record PageWire(IReadOnlyList<ConceptWire>? Items);
}
