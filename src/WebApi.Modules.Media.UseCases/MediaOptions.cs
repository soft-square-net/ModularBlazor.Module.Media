namespace soft.square.net.WebApi.Modules.Media.UseCases;

/// <summary>Module settings (section <c>Media</c>; defaults in the manifest, changed on the Host Modules page).</summary>
public sealed class MediaOptions
{
    /// <summary>The largest page a search returns.</summary>
    public int MaxPageSize { get; set; } = 100;

    /// <summary>
    /// The gateway's internal address, where Media calls Storage (<c>/api/storage/items/batch</c>) and Keywords
    /// (<c>/api/keywords/concepts</c>) as the caller.
    /// </summary>
    public string ApiBaseUrl { get; set; } = "http://localhost:5080";

    /// <summary>How many concepts a search query may stand for (Keywords' matches for the words typed).</summary>
    public int MaxExpandedConcepts { get; set; } = 20;

    /// <summary>How many days before their expiry a file's rights count as "expiring" (search filter, badges).</summary>
    public int RightsWarningDays { get; set; } = 30;

    /// <summary>
    /// Withdraw a file by itself when its rights end (reason <c>rights</c>); off unless set, then people are reminded
    /// instead. A tenant's own choice: <c>Media:Tenants:{tenant}:AutoWithdrawOnExpiry</c>.
    /// </summary>
    public bool AutoWithdrawOnExpiry { get; set; }

    /// <summary>What a tenant chose for itself, by tenant id.</summary>
    public Dictionary<string, MediaTenantOptions> Tenants { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool AutoWithdrawsOnExpiry(string? tenantId) =>
        tenantId is not null && Tenants.TryGetValue(tenantId, out var own) && own.AutoWithdrawOnExpiry is { } chosen
            ? chosen : AutoWithdrawOnExpiry;

    /// <summary>How often the expiry job runs (it also runs shortly after the module starts).</summary>
    public TimeSpan ExpiryCheckInterval { get; set; } = TimeSpan.FromDays(1);

    /// <summary>
    /// Media's own service client (client credentials), for the expiry job's automatic withdrawals only
    /// (<c>storage.withdraw</c>): the identity service's address, the client id and its secret.
    /// </summary>
    public string ServiceAuthority { get; set; } = "";
    public string ServiceClientId { get; set; } = "";
    public string ServiceClientSecret { get; set; } = "";
}

/// <summary>Settings a tenant may choose for itself (section <c>Media:Tenants:{tenant}</c>).</summary>
public sealed class MediaTenantOptions
{
    public bool? AutoWithdrawOnExpiry { get; set; }
}
