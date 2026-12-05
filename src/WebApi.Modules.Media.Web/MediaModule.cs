using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts;
using soft.square.net.WebApi.Contracts.Providers;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Modules.Media.UseCases.Takedown;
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
    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> States =
        new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            [RightsReminders.OpenState] = new Dictionary<string, string> { ["en"] = "Open", ["ar"] = "مفتوحة" },
            [RightsReminders.DoneState] = new Dictionary<string, string> { ["en"] = "Done", ["ar"] = "منتهية" }
        };

    public ModuleManifest Manifest { get; } = new("media", "Media", "0.1.0", "media")
    {
        Description = "Media: keywords (Keywords concepts), descriptions, alt text, captions, credits and rights (licence, holder, expiry) for Storage files, in Arabic and English, and search over them.",
        DefaultSettings = new Dictionary<string, string?>
        {
            ["Media:MaxPageSize"] = "100", ["Media:ApiBaseUrl"] = "http://localhost:5080", ["Media:MaxExpandedConcepts"] = "20",
            ["Media:RightsWarningDays"] = "30",
            // Per tenant: Media:Tenants:{tenant}:AutoWithdrawOnExpiry.
            ["Media:AutoWithdrawOnExpiry"] = "false", ["Media:ExpiryCheckInterval"] = "1.00:00:00",
            ["Media:ServiceAuthority"] = "", ["Media:ServiceClientId"] = "", ["Media:ServiceClientSecret"] = ""
        },
        // Asked before a post is published: refuses withdrawn files and files whose rights ended.
        Providers = [new ModuleProvider(ProviderContracts.PublishCheck, MediaPublishCheck.ProviderKey)],
        // The rights reminders in "My work"; the page opens the file.
        WorkItemTypes =
        [
            new(RightsReminders.ExpiringType)
            {
                PagePattern = "media?file={id}", ClosedStates = [RightsReminders.DoneState],
                Titles = new Dictionary<string, string> { ["en"] = "Rights ending", ["ar"] = "حقوق توشك على الانتهاء" },
                StateTitles = States
            },
            new(RightsReminders.ExpiredType)
            {
                PagePattern = "media?file={id}", ClosedStates = [RightsReminders.DoneState],
                Titles = new Dictionary<string, string> { ["en"] = "Rights ended", ["ar"] = "حقوق منتهية" },
                StateTitles = States
            }
        ],
        // The expiry job's automatic withdrawals (only when a tenant turns them on).
        ServiceClient = new ServiceClientRights("Media:ServiceClientId", ["storage.access", "storage.withdraw"]),
        Permissions = MediaPermissions.All,
        // Integration event patterns this module handles: the host binds the module's queue to them at install.
        Subscriptions = MediaEvents.Subscriptions
    };

    public void ConfigureServices(IServiceCollection services, IConfiguration settings) => services.AddServiceConfigs(settings);
}
