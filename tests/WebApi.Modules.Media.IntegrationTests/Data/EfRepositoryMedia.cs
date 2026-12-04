using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.Media.Core.MediaAggregate;

namespace soft.square.net.WebApi.Modules.Media.IntegrationTests.Data;

/// <summary>The mapping (owned texts and keywords) and the search specification on a real database.</summary>
public sealed class EfRepositoryMedia : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private readonly MediaDatabase _database = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    private async Task<MediaItem> AddAsync(string name, string? description, int[] concepts, string tenant = "acme", int hours = 0, string type = "image/jpeg")
    {
        await using var context = _database.For(tenant);
        var item = MediaItem.Create(new FileFacts(Guid.NewGuid(), name, type, 1, null, "up", Now.AddHours(hours)), "ana", Now);
        item.Describe([new("ar", description, null, null, null)], concepts.Select(c => new KeywordValues(c, $"ع{c}", $"c{c}")), "ana", Now);
        return await new EfRepository<MediaItem>(context).AddAsync(item, Ct);
    }

    private static MediaFilter Filter(string? q = null, int[]? concepts = null, int[]? expanded = null, MediaKind[]? kinds = null) =>
        new(SearchText.Words(q), concepts ?? [], expanded ?? [], kinds ?? [], null, null, null, null);

    [Fact]
    public async Task StoresTextsAndKeywordsForItsTenantOnly()
    {
        var saved = await AddAsync("a.jpg", "برج القاهرة", [3, 4]);

        await using (var acme = _database.For("acme"))
        {
            var item = (await new EfRepository<MediaItem>(acme).ListAsync(new MediaByIdsSpec([saved.Id]), Ct)).Single();
            item.TextIn("ar")!.Description.ShouldBe("برج القاهرة");
            item.Keywords.Select(k => k.ConceptId).ShouldBe([3, 4], ignoreOrder: true);
        }
        await using (var globex = _database.For("globex"))
            (await new EfRepository<MediaItem>(globex).ListAsync(new MediaByIdsSpec([saved.Id]), Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task SearchesWordsOrNamedConceptsWithFiltersInSql()
    {
        var tower = await AddAsync("tower.jpg", "برج القاهرة ليلاً", [1], hours: 1);
        var river = await AddAsync("nile.jpg", "النيل", [2], hours: 2);
        await AddAsync("report.pdf", "تقرير عن البرج", [1], hours: 3, type: "application/pdf");

        await using var context = _database.For("acme");
        var items = new EfRepository<MediaItem>(context);

        (await items.ListAsync(new MediaSearchSpec(Filter("برج القاهره"), 0, 10), Ct)).ShouldBeEmpty(); // ta marbuta and ha stay apart
        (await items.ListAsync(new MediaSearchSpec(Filter("برج القاهرة"), 0, 10), Ct)).Select(i => i.Id).ShouldBe([tower.Id]);
        (await items.ListAsync(new MediaSearchSpec(Filter("cairo", expanded: [2]), 0, 10), Ct)).Select(i => i.Id).ShouldBe([river.Id]);
        (await items.ListAsync(new MediaSearchSpec(Filter(concepts: [1], kinds: [MediaKind.Image]), 0, 10), Ct)).Select(i => i.Id).ShouldBe([tower.Id]);
    }
}
