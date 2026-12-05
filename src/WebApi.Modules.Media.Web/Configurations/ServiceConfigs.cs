using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Publishing;
using soft.square.net.WebApi.Modules.Media.UseCases.Takedown;
using soft.square.net.WebApi.Modules.Media.Infrastructure;
using soft.square.net.WebApi.Modules.Media.UseCases;
using soft.square.net.WebApi.Modules.Media.UseCases.Media;

namespace soft.square.net.WebApi.Modules.Media.Web.Configurations;

public static class ServiceConfigs
{
    /// <summary>
    /// Everything the module registers, in the module's own container (never the host's): settings, data access, any
    /// services the use cases share, and the mediator with every handler.
    /// </summary>
    public static IServiceCollection AddServiceConfigs(this IServiceCollection services, IConfiguration settings)
    {
        services.Configure<MediaOptions>(settings.GetSection("Media"));
        services.AddInfrastructureServices();

        // Services shared by several use cases go here (AddScoped<...>()); Mediator handlers need no registration.

        // Services shared by the takedown use cases, the event handlers and the expiry job.
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<RightsReminders>();
        services.AddScoped<TakedownStates>();
        services.AddScoped<RightsSweep>();
        // Content asks it before publishing a post (declared in the manifest as the "media" publish check).
        services.AddScoped<IPublishCheck, MediaPublishCheck>();

        // Integration event handlers, by event type pattern; the same patterns are the manifest's Subscriptions.
        foreach (var pattern in MediaEvents.Subscriptions)
        {
            if (pattern is MediaEvents.StorageWithdrawn or MediaEvents.StorageReinstated or MediaEvents.StorageVersioned)
                services.AddIntegrationHandler<WithdrawalEventsHandler>(pattern);
            else services.AddIntegrationHandler<StorageEventsHandler>(pattern);
        }

        services.AddMediatorSourceGen();
        return services;
    }
}
