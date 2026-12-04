using Ardalis.Specification;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.Media.Core.MediaAggregate;
using soft.square.net.WebApi.Modules.Media.UseCases;
using soft.square.net.WebApi.Modules.Media.UseCases.Media;

namespace soft.square.net.WebApi.Modules.Media.UnitTests.UseCases;

/// <summary>Substituted Storage, Keywords and repositories, with an in-memory list of media items.</summary>
public sealed class MediaFixture
{
    public const int Read = StorageFile.ReadExtendedAttributes;
    public const int ReadWrite = StorageFile.ReadExtendedAttributes | StorageFile.WriteExtendedAttributes;

    public IRepository<MediaItem> Items { get; } = Substitute.For<IRepository<MediaItem>>();
    public IReadRepository<MediaItem> ReadItems { get; } = Substitute.For<IReadRepository<MediaItem>>();
    public IStorageFiles Storage { get; } = Substitute.For<IStorageFiles>();
    public IConceptDirectory Concepts { get; } = Substitute.For<IConceptDirectory>();
    public IMediaHistory History { get; } = Substitute.For<IMediaHistory>();
    public IIntegrationEvents Events { get; } = Substitute.For<IIntegrationEvents>();
    public IAccessScopes Access { get; } = Substitute.For<IAccessScopes>();
    public TestClock Clock { get; } = new();
    public List<MediaItem> Known { get; } = [];
    private readonly Dictionary<Guid, StorageFile> _files = [];

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public MediaFixture()
    {
        Access.UserId.Returns("ana");
        Storage.GetAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(c => (IReadOnlyList<StorageFile>)[.. c.Arg<IReadOnlyCollection<Guid>>().Where(_files.ContainsKey).Select(id => _files[id])]);
        Items.ListAsync(Arg.Any<ISpecification<MediaItem>>(), Arg.Any<CancellationToken>())
            .Returns(c => c.Arg<ISpecification<MediaItem>>().Evaluate(Known).ToList());
        ReadItems.ListAsync(Arg.Any<ISpecification<MediaItem>>(), Arg.Any<CancellationToken>())
            .Returns(c => c.Arg<ISpecification<MediaItem>>().Evaluate(Known).ToList());
        Concepts.NamesAsync(Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>())
            .Returns(c => (IReadOnlyList<ConceptNames>)[.. c.Arg<IReadOnlyCollection<int>>().Where(i => i < 100).Select(i => new ConceptNames(i, $"ع{i}", $"c{i}"))]);
        Concepts.MatchAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([]);
    }

    public Guid File(int rights, string name = "photo.jpg", string type = "image/jpeg", DateTimeOffset? at = null,
        string by = "up", string? publicPath = null)
    {
        var id = Guid.NewGuid();
        _files[id] = new StorageFile(new FileFacts(id, name, type, 10, null, by, at ?? TestClock.Start), true, rights)
        {
            FileVersion = 2, Scan = "Clean", PublicPath = publicPath,
        };
        return id;
    }

    public MediaItem Described(Guid id, string description, params int[] concepts)
    {
        var item = MediaItem.Create(_files[id].Facts, "ana", TestClock.Start);
        item.Describe([new("en", description, null, null, null)], concepts.Select(c => new KeywordValues(c, $"ع{c}", $"c{c}")), "ana", TestClock.Start);
        Known.Add(item);
        return item;
    }

    public DescribeMediaHandler Describe => new(Items, Storage, Concepts, History, Events, Access, Clock);
    public ChangeKeywordsHandler Bulk => new(Items, Storage, Concepts, History, Events, Access, Clock);
    public SearchMediaHandler Search => new(ReadItems, Storage, Concepts, Options.Create(new MediaOptions()), Access);
}

public class DescribeMediaHandlerHandle
{
    private readonly MediaFixture _f = new();

    [Fact]
    public async Task CreatesTheItemRecordsHistoryAndPublishes()
    {
        var file = _f.File(MediaFixture.ReadWrite);

        var result = await _f.Describe.Handle(new DescribeMediaCommand(file, 0, [new("ar", "وصف", "بديل", null, null)], [7]), MediaFixture.Ct);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Version.ShouldBe(1);
        result.Value.Keywords.Single().NameEn.ShouldBe("c7");
        await _f.Items.Received(1).AddAsync(Arg.Is<MediaItem>(m => m.Id == file), Arg.Any<CancellationToken>());
        _f.History.Received(1).Add(Arg.Is<MediaChange>(c => c.FileId == file && c.Fields.Contains("keyword-added:7")));
        _f.Events.Received(1).Publish(MediaEvents.ItemDescribed, Arg.Any<MediaItemDescribed>(), Arg.Any<string>());
    }

    [Fact]
    public async Task NeedsWriteExtendedAttributesOnTheFile()
    {
        var readOnly = _f.File(MediaFixture.Read);
        var hidden = Guid.NewGuid();

        (await _f.Describe.Handle(new DescribeMediaCommand(readOnly, 0, [new("en", "x", null, null, null)], []), MediaFixture.Ct))
            .Status.ShouldBe(ResultStatus.Forbidden);
        (await _f.Describe.Handle(new DescribeMediaCommand(hidden, 0, [], []), MediaFixture.Ct)).Status.ShouldBe(ResultStatus.NotFound);
    }

    [Fact]
    public async Task RefusesStaleVersionsAndUnknownConcepts()
    {
        var file = _f.File(MediaFixture.ReadWrite);
        _f.Described(file, "first");

        (await _f.Describe.Handle(new DescribeMediaCommand(file, 0, [new("en", "second", null, null, null)], []), MediaFixture.Ct))
            .Status.ShouldBe(ResultStatus.Conflict);
        (await _f.Describe.Handle(new DescribeMediaCommand(file, 1, [], [500]), MediaFixture.Ct)).Status.ShouldBe(ResultStatus.Invalid);
    }
}

public class ChangeKeywordsHandlerHandle
{
    [Fact]
    public async Task ChangesTheFilesItMayAndSaysWhyItSkippedTheOthers()
    {
        var f = new MediaFixture();
        var mine = f.File(MediaFixture.ReadWrite);
        var described = f.File(MediaFixture.ReadWrite);
        f.Described(described, "kept", 1, 2);
        var readOnly = f.File(MediaFixture.Read);

        var result = await f.Bulk.Handle(new ChangeKeywordsCommand([mine, described, readOnly, Guid.NewGuid()], [3], [2]), MediaFixture.Ct);

        result.Value.Changed.ShouldBe([mine, described]);
        result.Value.Skipped.Count.ShouldBe(2);
        f.Known.Single(k => k.Id == described).Keywords.Select(k => k.ConceptId).ShouldBe([1, 3], ignoreOrder: true);
        await f.Items.Received(1).AddRangeAsync(Arg.Is<IEnumerable<MediaItem>>(m => m.Single().Id == mine), Arg.Any<CancellationToken>());
    }
}

public class SearchMediaHandlerHandle
{
    [Fact]
    public async Task ShowsOnlyFilesTheCallerMayReadNewestFirst()
    {
        var f = new MediaFixture();
        var old = f.File(MediaFixture.Read, at: TestClock.Start);
        var recent = f.File(MediaFixture.ReadWrite, at: TestClock.Start.AddDays(1));
        var hidden = f.File(0, at: TestClock.Start.AddDays(2));
        foreach (var id in new[] { old, recent, hidden }) f.Described(id, "Cairo tower");

        var page = (await f.Search.Handle(new SearchMediaQuery(Q: "tower"), MediaFixture.Ct)).Value;

        page.Items.Select(i => i.FileId).ShouldBe([recent, old]);
        page.Items[0].CanEdit.ShouldBeTrue();
        page.HasMore.ShouldBeFalse();
    }

    [Fact]
    public async Task AQueryAlsoFindsFilesTaggedWithAConceptItNames()
    {
        var f = new MediaFixture();
        var tagged = f.File(MediaFixture.Read);
        f.Described(tagged, "a skyline", 9);
        f.Described(f.File(MediaFixture.Read), "a river");
        f.Concepts.MatchAsync("القاهرة", Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([9]);

        var page = (await f.Search.Handle(new SearchMediaQuery(Q: "القاهرة"), MediaFixture.Ct)).Value;

        page.Items.Select(i => i.FileId).ShouldBe([tagged]);
    }

    [Fact]
    public async Task FiltersByConceptKindAndPages()
    {
        var f = new MediaFixture();
        for (var i = 0; i < 3; i++) f.Described(f.File(MediaFixture.Read, at: TestClock.Start.AddHours(i)), "photo", 4);
        f.Described(f.File(MediaFixture.Read, "a.pdf", "application/pdf"), "report", 4);

        var first = (await f.Search.Handle(new SearchMediaQuery(ConceptIds: [4], Kinds: [MediaKind.Image], Take: 2), MediaFixture.Ct)).Value;
        var second = (await f.Search.Handle(new SearchMediaQuery(ConceptIds: [4], Kinds: [MediaKind.Image], Skip: 2, Take: 2), MediaFixture.Ct)).Value;

        first.Items.Count.ShouldBe(2);
        first.HasMore.ShouldBeTrue();
        second.Items.Count.ShouldBe(1);
        second.HasMore.ShouldBeFalse();
    }

    [Fact]
    public async Task MeMeansTheCaller()
    {
        var f = new MediaFixture();
        var mine = f.File(MediaFixture.Read, by: "ana");
        f.Described(mine, "photo");
        f.Described(f.File(MediaFixture.Read, by: "omar"), "photo");

        var page = (await f.Search.Handle(new SearchMediaQuery(UploadedBy: "me"), MediaFixture.Ct)).Value;

        page.Items.Select(i => i.FileId).ShouldBe([mine]);
    }

    [Fact]
    public async Task PublicOnlyKeepsFilesInPublicFoldersWithWhatStorageSays()
    {
        var f = new MediaFixture();
        var published = f.File(MediaFixture.Read, publicPath: "/api/storage/public/acme/1/a.jpg");
        f.Described(published, "photo");
        f.Described(f.File(MediaFixture.Read), "photo");

        var page = (await f.Search.Handle(new SearchMediaQuery(PublicOnly: true), MediaFixture.Ct)).Value;

        var item = page.Items.ShouldHaveSingleItem();
        item.FileId.ShouldBe(published);
        item.PublicPath.ShouldBe("/api/storage/public/acme/1/a.jpg");
        item.Scan.ShouldBe("Clean");
        item.FileVersion.ShouldBe(2);
    }
}

public class StorageEventsHandlerHandle
{
    [Fact]
    public async Task TakesADeletedFileOutOfSearchAndBringsItBack()
    {
        var f = new MediaFixture();
        var item = f.Described(f.File(MediaFixture.Read), "x");
        f.Items.GetByIdAsync(item.Id, Arg.Any<CancellationToken>()).Returns(item);
        var handler = new StorageEventsHandler(f.Items);

        await handler.HandleAsync(Envelope(MediaEvents.StorageDeleted, item.Id), MediaFixture.Ct);
        item.FileDeleted.ShouldBeTrue();
        await handler.HandleAsync(Envelope(MediaEvents.StorageRestored, item.Id), MediaFixture.Ct);
        item.FileDeleted.ShouldBeFalse();
    }

    private static IntegrationEnvelope Envelope(string type, Guid id) =>
        new(Guid.NewGuid(), type, "acme", $"item:{id}", TestClock.Start, "c-1", "storage",
            System.Text.Json.JsonSerializer.SerializeToElement(new StorageItemChanged("item.deleted", id, "File", "x.jpg", null, 1, "ana", TestClock.Start),
                IntegrationEnvelope.JsonOptions));
}
