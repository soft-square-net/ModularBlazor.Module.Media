using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.Media.Core.TakedownAggregate;
using soft.square.net.WebApi.Modules.Media.UseCases;
using soft.square.net.WebApi.Modules.Media.UseCases.Media;
using soft.square.net.WebApi.Modules.Media.UseCases.Takedown;

namespace soft.square.net.WebApi.Modules.Media.Infrastructure.Http;

/// <summary>
/// Media's own access token (client credentials, <c>Media:ServiceAuthority</c>, <c>ServiceClientId</c> and
/// <c>ServiceClientSecret</c>), for the expiry job. Null when not set up or the identity service does not answer.
/// Cached until a minute before it expires (a singleton).
/// </summary>
public sealed class MediaServiceToken(IHttpClientFactory clients, IOptions<MediaOptions> options)
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private string? _token;
    private DateTimeOffset _expires;

    public async Task<string?> GetAsync(CancellationToken ct)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.ServiceAuthority) || string.IsNullOrWhiteSpace(o.ServiceClientId) || string.IsNullOrWhiteSpace(o.ServiceClientSecret))
            return null;
        await _lock.WaitAsync(ct);
        try
        {
            if (_token is not null && _expires > DateTimeOffset.UtcNow.AddMinutes(1)) return _token;
            using var http = clients.CreateClient(nameof(MediaServiceToken));
            using var response = await http.PostAsync($"{o.ServiceAuthority.TrimEnd('/')}/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = o.ServiceClientId,
                ["client_secret"] = o.ServiceClientSecret,
                ["scope"] = "api"
            }), ct);
            if (!response.IsSuccessStatusCode) return null;
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (!json.RootElement.TryGetProperty("access_token", out var t) || t.GetString() is not { Length: > 0 } token) return null;
            _token = token;
            _expires = DateTimeOffset.UtcNow.AddSeconds(json.RootElement.TryGetProperty("expires_in", out var e) && e.TryGetInt32(out var s) ? s : 300);
            return _token;
        }
        catch (Exception e) when (MediaGateway.Unreachable(e, ct))
        {
            return null;
        }
        finally { _lock.Release(); }
    }
}

/// <summary>Storage's takedown routes through the gateway: as the caller, or as Media's service client when there is none.</summary>
public sealed class StorageWithdrawals(MediaGateway gateway, MediaServiceToken service) : IStorageWithdrawals
{
    public async Task<StorageCall> WithdrawAsync(Guid fileId, int? version, WithdrawalReason reason, string? note, CancellationToken ct)
    {
        try
        {
            var http = await ClientAsync(ct);
            if (http is null) return new StorageCall(StorageCallStatus.Forbidden, "Media has no service client (Media:ServiceClientId) to withdraw with.");
            using var response = await http.PostAsJsonAsync($"api/storage/items/{fileId:D}/withdraw",
                new { version, reason = reason.ToString().ToLowerInvariant(), note }, MediaGateway.Json, ct);
            if (response.IsSuccessStatusCode)
            {
                var done = await response.Content.ReadFromJsonAsync<WithdrawalWire>(MediaGateway.Json, ct);
                return new StorageCall(StorageCallStatus.Done, At: done?.At);
            }
            var detail = await DetailAsync(response, ct);
            return response.StatusCode switch
            {
                HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized => new StorageCall(StorageCallStatus.Forbidden, detail),
                HttpStatusCode.NotFound => new StorageCall(StorageCallStatus.NotFound, detail),
                HttpStatusCode.Conflict => new StorageCall(StorageCallStatus.Conflict, detail),
                HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity => new StorageCall(StorageCallStatus.Invalid, detail),
                _ => throw new ModuleUnavailableException($"Storage answered {(int)response.StatusCode} {response.ReasonPhrase}."),
            };
        }
        catch (Exception e) when (MediaGateway.Unreachable(e, ct))
        {
            throw new ModuleUnavailableException("Storage could not be reached.", e);
        }
    }

    public async Task<IReadOnlyList<StorageWithdrawal>?> ListAsync(Guid fileId, CancellationToken ct)
    {
        var rows = await ReadAsync<List<WithdrawalWire>>($"api/storage/items/{fileId:D}/withdrawals", ct);
        return rows is null ? null : [.. rows.Select(w => new StorageWithdrawal(w.Version,
            Enum.TryParse<WithdrawalReason>(w.Reason, ignoreCase: true, out var reason) ? reason : WithdrawalReason.Legal,
            w.Note, w.By, w.At, w.ReinstatedAt))];
    }

    public async Task<IReadOnlyList<StorageHold>?> HoldsAsync(Guid fileId, CancellationToken ct) =>
        await ReadAsync<List<StorageHold>>($"api/storage/items/{fileId:D}/holds", ct);

    public async Task<IReadOnlyList<StorageVersion>?> VersionsAsync(Guid fileId, CancellationToken ct) =>
        (await ReadAsync<ItemWire>($"api/storage/items/{fileId:D}", ct))?.Versions;

    private async Task<T?> ReadAsync<T>(string path, CancellationToken ct) where T : class
    {
        try
        {
            var http = await ClientAsync(ct);
            if (http is null) return null;
            using var response = await http.GetAsync(path, ct);
            // Refused, unknown, or a Storage without this route yet.
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound) return null;
            if (!response.IsSuccessStatusCode) throw new ModuleUnavailableException($"Storage answered {(int)response.StatusCode} {response.ReasonPhrase}.");
            return await response.Content.ReadFromJsonAsync<T>(MediaGateway.Json, ct);
        }
        catch (Exception e) when (MediaGateway.Unreachable(e, ct))
        {
            throw new ModuleUnavailableException("Storage could not be reached.", e);
        }
    }

    private async Task<HttpClient?> ClientAsync(CancellationToken ct)
    {
        var http = gateway.Client();
        if (gateway.HasCaller) return http;
        if (await service.GetAsync(ct) is not { } token) return null;
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return http;
    }

    private static async Task<string?> DetailAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            foreach (var name in (string[])["detail", "title"])
                if (json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty(name, out var v) && v.GetString() is { Length: > 0 } text)
                    return text;
        }
        catch (JsonException) { }
        return null;
    }

    /// <summary>What is read of Storage's <c>WithdrawalDto</c>.</summary>
    public sealed record WithdrawalWire(int? Version, string? Reason, string? Note, string? By, DateTimeOffset At, DateTimeOffset? ReinstatedAt);

    /// <summary>What is read of Storage's <c>ItemDetail</c>.</summary>
    public sealed record ItemWire(IReadOnlyList<StorageVersion>? Versions);
}

/// <summary>Content's post as the caller may see it (<c>GET /api/content/posts/{id}</c>); null when it cannot be read.</summary>
public sealed class ContentPosts(MediaGateway gateway) : IPostSource
{
    public async Task<SourcePost?> GetAsync(string postId, CancellationToken ct)
    {
        try
        {
            using var response = await gateway.Client().GetAsync($"api/content/posts/{Uri.EscapeDataString(postId)}", ct);
            if (!response.IsSuccessStatusCode) return null;
            var post = await response.Content.ReadFromJsonAsync<SourcePost>(MediaGateway.Json, ct);
            return post is { Document.ValueKind: JsonValueKind.Object } ? post : null;
        }
        catch (Exception e) when (MediaGateway.Unreachable(e, ct))
        {
            return null;
        }
    }
}
