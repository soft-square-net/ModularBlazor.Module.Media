using System.Reflection;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.Media.Core.MediaAggregate;
using soft.square.net.WebApi.Modules.Media.Core.TakedownAggregate;

namespace soft.square.net.WebApi.Modules.Media.Infrastructure.Data;

/// <summary>
/// The module's tenant data: schema "media" in each tenant's database (table prefix on engines without schemas).
/// The platform's <see cref="TenantDbContext"/> adds the tenant filter on every <c>ITenantOwned</c> entity, stamps the
/// tenant on save and dispatches domain events. The entity mappings are the <c>IEntityTypeConfiguration</c> classes in
/// <c>Data/Config</c>; the migrations, one set per engine, are in <c>Data/Migrations/&lt;Provider&gt;</c>.
/// <para><see cref="UsesIntegrationEvents"/> maps the platform's integration outbox and inbox (tables
/// <c>integration_outbox</c> and <c>integration_inbox</c> in this schema; migration <c>IntegrationEvents</c>). A module
/// that neither publishes nor subscribes removes the override, that migration and <c>AddIntegrationEvents</c>.</para>
/// </summary>
public sealed class MediaDbContext(DbContextOptions<MediaDbContext> options, ITenantContext tenant) : TenantDbContext(options, tenant)
{
    protected override string Schema => "media";

    protected override bool UsesIntegrationEvents => true;

    public DbSet<MediaItem> Items => Set<MediaItem>();
    public DbSet<MediaChange> Changes => Set<MediaChange>();
    public DbSet<FileWithdrawal> Withdrawals => Set<FileWithdrawal>();
    public DbSet<RightsReminder> Reminders => Set<RightsReminder>();

    protected override void ConfigureModel(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        // SQLite (the integration tests) cannot compare or sort DateTimeOffset in SQL; search sorts and filters by upload
        // date. Stored as a number there, EF's documented workaround. The four real engines are unaffected.
        if (Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite")
        {
            configurationBuilder.Properties<DateTimeOffset>().HaveConversion<Microsoft.EntityFrameworkCore.Storage.ValueConversion.DateTimeOffsetToBinaryConverter>();
            configurationBuilder.Properties<DateTimeOffset?>().HaveConversion<Microsoft.EntityFrameworkCore.Storage.ValueConversion.DateTimeOffsetToBinaryConverter>();
        }
    }
}
