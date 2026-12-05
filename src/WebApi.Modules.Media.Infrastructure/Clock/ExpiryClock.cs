using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.Media.UseCases;
using soft.square.net.WebApi.Modules.Media.UseCases.Takedown;

namespace soft.square.net.WebApi.Modules.Media.Infrastructure.Clock;

/// <summary>The tenants the module serves on this replica, added once their database is migrated.</summary>
public sealed class ExpiryTenants : ITenantInitializer
{
    private readonly ConcurrentDictionary<string, bool> _ready = new(StringComparer.OrdinalIgnoreCase);

    public Task InitializeAsync(TenantInfo tenant, CancellationToken ct)
    {
        _ready[tenant.Id] = true;
        return Task.CompletedTask;
    }

    public bool IsReady(string tenantId) => _ready.ContainsKey(tenantId);
}

/// <summary>
/// Runs <see cref="RightsSweep"/> for every active tenant, shortly after the module starts and then every
/// <c>Media:ExpiryCheckInterval</c> (a day). One replica at a time per tenant: an advisory lock in its database.
/// </summary>
public sealed class ExpiryClock(
    IServiceProvider services, ITenantDirectory tenants, ExpiryTenants ready, TenantDatabases databases,
    IOptions<MediaOptions> options, ILogger<ExpiryClock> log) : BackgroundService
{
    public const string LockName = "media:expiry";
    private static readonly TimeSpan FirstRun = TimeSpan.FromMinutes(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = options.Value.ExpiryCheckInterval > TimeSpan.Zero ? options.Value.ExpiryCheckInterval : TimeSpan.FromDays(1);
        try
        {
            await Task.Delay(interval < FirstRun ? interval : FirstRun, stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                foreach (var tenant in tenants.All.Where(t => t.IsActive && ready.IsReady(t.Id)))
                    await RunAsync(tenant, stoppingToken);
                await Task.Delay(interval, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The module is unloading.
        }
    }

    private async Task RunAsync(TenantInfo tenant, CancellationToken ct)
    {
        try
        {
            var server = databases.ServerOf(tenant);
            var connection = server.Adapter.LockConnectionString(server.ConnectionString, databases.ConnectionString(tenant));
            await using var held = await server.Adapter.TryLockAsync(connection, $"{tenant.DatabaseName}:{LockName}", ct);
            if (held is null) return; // another replica runs it
            await using var scope = services.CreateTenantScope(tenant);
            await scope.ServiceProvider.GetRequiredService<RightsSweep>().RunAsync(tenant.Id, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            log.LogWarning(e, "Media's expiry job could not run for tenant {Tenant}; it tries again at the next run.", tenant.Id);
        }
    }
}
