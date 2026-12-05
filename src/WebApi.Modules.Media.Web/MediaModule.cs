using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts;
using soft.square.net.WebApi.Modules.Media.Web.Configurations;

namespace soft.square.net.WebApi.Modules.Media.Web;

/// <summary>
/// The module: its manifest (id, name, version, route prefix, default settings, permissions) and its services.
/// This is the composition root (the Ardalis template's Program.cs): the runtime creates it, reads the manifest and
/// calls <see cref="ConfigureServices"/> on the module's own container; the endpoints are in
/// <see cref="MediaRoutes"/>, mapped under <c>/api/media</c>. Tenant data, schema "media".
/// </summary>
public sealed class MediaModule : IRuntimeModule
{
    public ModuleManifest Manifest { get; } = new("media", "Media", "0.1.0", "media")
    {
        Description = "Media: keywords (Keywords concepts), descriptions, alt text, captions, credits and rights (licence, holder, expiry) for Storage files, in Arabic and English, and search over them.",
        DefaultSettings = new Dictionary<string, string?>
        {
            ["Media:MaxPageSize"] = "100", ["Media:ApiBaseUrl"] = "http://localhost:5080", ["Media:MaxExpandedConcepts"] = "20",
            ["Media:RightsWarningDays"] = "30"
        },
        Permissions = MediaPermissions.All,
        // Integration event patterns this module handles: the host binds the module's queue to them at install.
        Subscriptions = MediaEvents.Subscriptions
    };

    public void ConfigureServices(IServiceCollection services, IConfiguration settings) => services.AddServiceConfigs(settings);
}
