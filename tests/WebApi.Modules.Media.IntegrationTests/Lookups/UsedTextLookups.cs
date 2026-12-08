using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.Media.Core.MediaAggregate;
using soft.square.net.WebApi.Modules.Media.Infrastructure.Data;
using soft.square.net.WebApi.Modules.Media.IntegrationTests.Data;
using soft.square.net.WebApi.Modules.Media.UseCases;
using soft.square.net.WebApi.Modules.Media.Web.Lookups;

namespace soft.square.net.WebApi.Modules.Media.IntegrationTests.Lookups;

/// <summary><c>media.credits</c> and <c>media.rights-holders</c>: their declaration and their sources on a real database.</summary>
public sealed class UsedTextLookups : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);
    private readonly MediaDatabase _database = new();
    private readonly RecordingLookupBuilder _lookups = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public UsedTextLookups() => new MediaLookups().Register(_lookups);

    public void Dispose() => _database.Dispose();

    private RecordingLookupBuilder.Recorded<UsedTextRow> Credits => _lookups.Get<UsedTextRow>(MediaLookups.Credits);
    private RecordingLookupBuilder.Recorded<UsedTextRow> Holders => _lookups.Get<UsedTextRow>(MediaLookups.RightsHolders);

    private async Task AddAsync(string? creditAr, string? creditEn = null, string? holder = null, string tenant = "acme", bool deleted = false)
    {
        await using var context = _database.For(tenant);
        var item = MediaItem.Create(new FileFacts(Guid.NewGuid(), "a.jpg", "image/jpeg", 1, null, "up", Now), "ana", Now);
        item.Describe([new("ar", null, null, null, creditAr), new("en", null, null, null, creditEn)], [], "ana", Now);
        if (holder is not null) item.SetRights(new MediaRightsValues(RightsLicence.Licensed, Holder: holder), "ana", Now);
        if (deleted) item.MarkFileDeleted();
        await new EfRepository<MediaItem>(context).AddAsync(item, Ct);
    }

    private static Dictionary<string, int> Counts(IEnumerable<UsedTextRow> rows) => rows.ToDictionary(r => r.Text, r => r.Uses);

    [Fact]
    public void DeclaresBothBehindTheAccessPermissionWithTheTextAsKey()
    {
        foreach (var lookup in new[] { Credits, Holders })
        {
            lookup.PermissionName.ShouldBe(MediaPermissions.Access);
            lookup.SourceFactory.ShouldNotBeNull();
            lookup.KeyExpression!.Body.ToString().ShouldBe("r.Text");
            lookup.TextExpression!.Body.ToString().ShouldBe("r.Text");
            lookup.SearchFields.ShouldBe([nameof(UsedTextRow.Text)]);
            lookup.ColumnFields.ShouldBe([nameof(UsedTextRow.Uses)]);
        }
    }

    [Fact]
    public async Task CreditsListEachTextOnceWithTheFilesUsingIt()
    {
        await AddAsync("وكالة الأنباء", "News Agency");
        await AddAsync("وكالة الأنباء", "وكالة الأنباء"); // same credit in both languages: one file
        await AddAsync("تصوير: سارة");
        await AddAsync(null, "   ");                     // blank: trimmed to nothing
        await AddAsync("ملف محذوف", deleted: true);
        await AddAsync("وكالة الأنباء", tenant: "globex");

        await using var context = _database.For("acme");
        Counts(Credits.Search(new Services(context))).ShouldBe(new Dictionary<string, int>
        {
            ["News Agency"] = 1,
            ["تصوير: سارة"] = 1,
            ["وكالة الأنباء"] = 2,
        }, ignoreOrder: true);
    }

    [Fact]
    public async Task CreditsSearchOrderAndResolveInSql()
    {
        await AddAsync("وكالة الأنباء");
        await AddAsync("وكالة رويترز");
        await AddAsync("تصوير: سارة");

        await using var context = _database.For("acme");
        var services = new Services(context);
        Credits.Search(services, "وكالة").Select(r => r.Text).ShouldBe(["وكالة الأنباء", "وكالة رويترز"]);
        Credits.Search(services, take: 1).Select(r => r.Text).ShouldBe(["تصوير: سارة"]);
        Credits.Resolve(services, "وكالة رويترز", "غير موجود").Select(r => r.Text).ShouldBe(["وكالة رويترز"]);
    }

    [Fact]
    public async Task RightsHoldersCountTheFilesOfTheTenant()
    {
        await AddAsync(null, holder: "مؤسسة الأهرام");
        await AddAsync(null, holder: "مؤسسة الأهرام");
        await AddAsync(null, holder: "Getty Images");
        await AddAsync(null);
        await AddAsync(null, holder: "ملف محذوف", deleted: true);
        await AddAsync(null, holder: "مؤسسة الأهرام", tenant: "globex");

        await using var context = _database.For("acme");
        var services = new Services(context);
        Counts(Holders.Search(services)).ShouldBe(new Dictionary<string, int>
        {
            ["Getty Images"] = 1,
            ["مؤسسة الأهرام"] = 2,
        }, ignoreOrder: true);
        Holders.Search(services, "Getty").Select(r => r.Text).ShouldBe(["Getty Images"]);
        Holders.Resolve(services, "مؤسسة الأهرام").Single().Uses.ShouldBe(2);
    }

    private sealed class Services(MediaDbContext context) : IServiceProvider
    {
        public object? GetService(Type serviceType) => serviceType == typeof(MediaDbContext) ? context : null;
    }
}
