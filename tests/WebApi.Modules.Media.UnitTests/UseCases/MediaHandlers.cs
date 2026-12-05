using Ardalis.Specification;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.Media.Core.MediaAggregate;
using soft.square.net.WebApi.Modules.Media.UseCases;
using soft.square.net.WebApi.Modules.Media.UseCases.Media;
using soft.square.net.WebApi.Modules.Media.Core.TakedownAggregate;
using soft.square.net.WebApi.Modules.Media.UseCases.Takedown;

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

    public IOptions<MediaOptions> Settings { get; } = Options.Create(new MediaOptions());

    /// <summary>The caller holds media.rights.</summary>
    public void ManagesRights() =>
        Access.HasPermissionAsync(MediaPermissions.Rights, Arg.Any<CancellationToken>()).Returns(true);

    public DescribeMediaHandler Describe => new(Items, Storage, Concepts, History, Events, Access, Clock, Settings);
    public ChangeKeywordsHandler Bulk => new(Items, Storage, Concepts, History, Events, Access, Clock);
    public SearchMediaHandler Search => new(ReadItems, Storage, Concepts, Settings, Access, Clock, Takedown);
    public GetMediaHandler Get => new(Items, Storage, Access, Clock, Settings, Takedown);
    public SetRightsHandler Rights => new(Items, Storage, History, Events, Access, Clock, Settings,
        new RightsReminders(NoReminders(), Events, Clock));
    public TakedownStates Takedown
    {
        get
        {
            var withdrawals = Substitute.For<IReadRepository<FileWithdrawal>>();
            withdrawals.ListAsync(Arg.Any<ISpecification<FileWithdrawal>>(), Arg.Any<CancellationToken>()).Returns([]);
            var reminders = Substitute.For<IReadRepository<RightsReminder>>();
            reminders.ListAsync(Arg.Any<ISpecification<RightsReminder>>(), Arg.Any<CancellationToken>()).Returns([]);
            return new TakedownStates(withdrawals, reminders, Access);
        }
    }

    public static IRepository<RightsReminder> NoReminders()
    {
        var reminders = Substitute.For<IRepository<RightsReminder>>();
        reminders.ListAsync(Arg.Any<ISpecification<RightsReminder>>(), Arg.Any<CancellationToken>()).Returns([]);
        return reminders;
    }
    public RightsDueHandler Due => new(ReadItems, Storage, Access, Clock, Settings);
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
        var handler = new StorageEventsHandler(f.Items, new RightsReminders(MediaFixture.NoReminders(), f.Events, f.Clock));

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

public class SetRightsHandlerHandle
{
    private static readonly MediaRightsValues Agency = new(RightsLicence.Agency, Holder: "AFP", ExpiresAt: TestClock.Start.AddDays(10));

    [Fact]
    public async Task NeedsTheRightsPermission()
    {
        var f = new MediaFixture();
        var file = f.File(MediaFixture.ReadWrite);

        var result = await f.Rights.Handle(new SetRightsCommand(file, 0, Agency), MediaFixture.Ct);

        result.Status.ShouldBe(ResultStatus.Forbidden);
        f.History.DidNotReceive().Add(Arg.Any<MediaChange>());
    }

    [Fact]
    public async Task RecordsRightsOnAFileTheCallerCanOnlyReadWithHistoryAndAnEvent()
    {
        var f = new MediaFixture();
        f.ManagesRights();
        var file = f.File(MediaFixture.Read);

        var result = await f.Rights.Handle(new SetRightsCommand(file, 0, Agency), MediaFixture.Ct);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Version.ShouldBe(1);
        result.Value.CanEdit.ShouldBeFalse();
        result.Value.Rights.Licence.ShouldBe(RightsLicence.Agency);
        result.Value.Rights.State.ShouldBe(RightsState.Expiring);
        result.Value.Rights.DaysLeft.ShouldBe(10);
        result.Value.Rights.CanManage.ShouldBeTrue();
        f.History.Received(1).Add(Arg.Is<MediaChange>(c => c.Fields == "licence rights-holder expires"));
        f.Events.Received(1).Publish(MediaEvents.RightsChanged,
            Arg.Is<MediaRightsChanged>(e => e.FileId == file && e.ExpiresAt == Agency.ExpiresAt && e.PreviousExpiresAt == null && e.Licence == "Agency"),
            MediaEvents.FileSubject(file));
        await f.Items.Received(1).AddAsync(Arg.Any<MediaItem>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RefusesAStaleVersionAndUnseenFiles()
    {
        var f = new MediaFixture();
        f.ManagesRights();
        var file = f.File(MediaFixture.Read);
        f.Described(file, "seen");

        (await f.Rights.Handle(new SetRightsCommand(file, 0, Agency), MediaFixture.Ct)).Status.ShouldBe(ResultStatus.Conflict);
        (await f.Rights.Handle(new SetRightsCommand(f.File(0), 0, Agency), MediaFixture.Ct)).Status.ShouldBe(ResultStatus.NotFound);
    }

    [Fact]
    public async Task InvalidDatesAreRefusedByTheItem()
    {
        var f = new MediaFixture();
        f.ManagesRights();
        var file = f.File(MediaFixture.Read);

        await Should.ThrowAsync<DomainException>(async () => await f.Rights.Handle(
            new SetRightsCommand(file, 0, new(RightsLicence.Own, ValidFrom: TestClock.Start, ExpiresAt: TestClock.Start.AddDays(-1))), MediaFixture.Ct));
    }
}

public class RightsInAnswers
{
    [Fact]
    public async Task GetShowsTheStateAndWhetherTheCallerManagesRights()
    {
        var f = new MediaFixture();
        var file = f.File(MediaFixture.Read);
        f.Described(file, "x").SetRights(new(RightsLicence.Own, ExpiresAt: TestClock.Start.AddDays(-2)), "r", TestClock.Start);
        var blank = f.File(MediaFixture.Read);

        var files = (await f.Get.Handle(new GetMediaQuery([file, blank]), MediaFixture.Ct)).Value;

        files[0].Rights.State.ShouldBe(RightsState.Expired);
        files[0].Rights.DaysLeft.ShouldBe(-2);
        files[0].Rights.CanManage.ShouldBeFalse();
        files[1].Rights.State.ShouldBe(RightsState.Unknown);

        f.ManagesRights();
        (await f.Get.Handle(new GetMediaQuery([file]), MediaFixture.Ct)).Value[0].Rights.CanManage.ShouldBeTrue();
    }

    [Fact]
    public async Task SearchFiltersByRightsStateAndLicence()
    {
        var f = new MediaFixture();
        var now = TestClock.Start;
        MediaItem Item(RightsLicence licence, int? endsInDays)
        {
            var item = f.Described(f.File(MediaFixture.Read), "photo");
            item.SetRights(new(licence, ExpiresAt: endsInDays is { } d ? now.AddDays(d) : null), "r", now);
            return item;
        }
        var soon = Item(RightsLicence.Agency, 5);
        var sooner = Item(RightsLicence.Agency, 2);
        var gone = Item(RightsLicence.Licensed, -1);
        var own = Item(RightsLicence.Own, null);
        var later = Item(RightsLicence.Agency, 50);
        var unknown = f.Described(f.File(MediaFixture.Read), "photo");

        async Task<IEnumerable<Guid>> Ids(SearchMediaQuery q) => (await f.Search.Handle(q, MediaFixture.Ct)).Value.Items.Select(i => i.FileId);

        (await Ids(new SearchMediaQuery(Rights: RightsState.Expiring))).ShouldBe([sooner.Id, soon.Id]);
        (await Ids(new SearchMediaQuery(Rights: RightsState.Expiring, ExpiringDays: 60))).ShouldBe([sooner.Id, soon.Id, later.Id]);
        (await Ids(new SearchMediaQuery(Rights: RightsState.Expired))).ShouldBe([gone.Id]);
        (await Ids(new SearchMediaQuery(Rights: RightsState.Unknown))).ShouldBe([unknown.Id]);
        (await Ids(new SearchMediaQuery(Rights: RightsState.Valid))).ShouldBe([own.Id, later.Id], ignoreOrder: true);
        (await Ids(new SearchMediaQuery(Licences: [RightsLicence.Licensed, RightsLicence.Own]))).ShouldBe([gone.Id, own.Id], ignoreOrder: true);
        (await f.Search.Handle(new SearchMediaQuery(ExpiringDays: -1), MediaFixture.Ct)).Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public async Task TheDueListIsForRightsManagersAndSoonestFirst()
    {
        var f = new MediaFixture();
        var now = TestClock.Start;
        var late = f.Described(f.File(MediaFixture.Read), "a");
        late.SetRights(new(RightsLicence.Agency, ExpiresAt: now.AddDays(20)), "r", now);
        var early = f.Described(f.File(MediaFixture.Read), "b");
        early.SetRights(new(RightsLicence.Agency, ExpiresAt: now.AddDays(-1)), "r", now);
        var hidden = f.Described(f.File(0), "c");
        hidden.SetRights(new(RightsLicence.Agency, ExpiresAt: now.AddDays(1)), "r", now);
        f.Described(f.File(MediaFixture.Read), "d").SetRights(new(RightsLicence.Agency, ExpiresAt: now.AddDays(90)), "r", now);

        (await f.Due.Handle(new RightsDueQuery(), MediaFixture.Ct)).Status.ShouldBe(ResultStatus.Forbidden);

        f.ManagesRights();
        var due = (await f.Due.Handle(new RightsDueQuery(), MediaFixture.Ct)).Value;
        due.Select(d => d.FileId).ShouldBe([early.Id, late.Id]);
        due[0].State.ShouldBe(RightsState.Expired);
        (await f.Due.Handle(new RightsDueQuery(After: now), MediaFixture.Ct)).Value.Select(d => d.FileId).ShouldBe([late.Id]);
    }
}
