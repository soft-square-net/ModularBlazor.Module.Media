using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.Media.Infrastructure.Clock;
using soft.square.net.WebApi.Modules.Media.UseCases.Takedown;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.Media.Infrastructure.Data;
using soft.square.net.WebApi.Modules.Media.Infrastructure.Http;
using soft.square.net.WebApi.Modules.Media.UseCases.Media;

namespace soft.square.net.WebApi.Modules.Media.Infrastructure;

public static class InfrastructureServiceExtensions
{
    /// <summary>
    /// The module's data access, in the module's own container: the tenant DbContext, and through it
    /// <c>IRepository&lt;T&gt;</c> / <c>IReadRepository&lt;T&gt;</c> for every aggregate root (MediaItem, MediaChange) and the
    /// domain event dispatcher. The connection comes from the tenant, so there is no connection string here.
    /// <para>Integration events: <c>IIntegrationEvents</c> (publish through the outbox), the after-commit sender, the
    /// outbox sweeper and the inbox the host delivers subscribed events to. All in the module's container, so they stop
    /// with the module.</para>
    /// </summary>
    public static IServiceCollection AddInfrastructureServices(this IServiceCollection services)
    {
        services.AddTenantDbContext<MediaDbContext>();
        services.AddIntegrationEvents<MediaDbContext>(o => o.Source = "media");
        services.AddScoped<IMediaHistory, MediaHistory>();

        // Storage and Keywords, as the caller, through the gateway.
        services.AddHttpContextAccessor();
        services.AddHttpClient(MediaGateway.ClientName, http => http.Timeout = TimeSpan.FromSeconds(20));
        services.AddScoped<MediaGateway>();
        services.AddScoped<IStorageFiles, StorageFiles>();
        services.AddScoped<IConceptDirectory, KeywordsConcepts>();

        // Takedowns: Storage's withdraw routes and Content's posts, and the daily expiry job.
        services.AddHttpClient(nameof(MediaServiceToken), http => http.Timeout = TimeSpan.FromSeconds(20));
        services.AddSingleton<MediaServiceToken>();
        services.AddScoped<IStorageWithdrawals, StorageWithdrawals>();
        services.AddScoped<IPostSource, ContentPosts>();
        services.AddSingleton<ExpiryTenants>();
        services.AddSingleton<ITenantInitializer>(p => p.GetRequiredService<ExpiryTenants>());
        services.AddHostedService<ExpiryClock>();
        return services;
    }
}
