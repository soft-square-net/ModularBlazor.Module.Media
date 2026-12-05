using System.Globalization;
using System.Text.Json;
using Ardalis.Specification;
using Microsoft.Extensions.Logging.Abstractions;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Publishing;
using soft.square.net.WebApi.Contracts.WorkItems;
using soft.square.net.WebApi.Modules.Media.Core.MediaAggregate;
using soft.square.net.WebApi.Modules.Media.Core.TakedownAggregate;
using soft.square.net.WebApi.Modules.Media.UseCases;
using soft.square.net.WebApi.Modules.Media.UseCases.Media;
using soft.square.net.WebApi.Modules.Media.UseCases.Takedown;

namespace soft.square.net.WebApi.Modules.Media.UnitTests.UseCases;

/// <summary>The takedown side of the fixture: in-memory withdrawals and reminders, and a fake Storage and Content.</summary>
public sealed class TakedownFixture
{
    public MediaFixture F { get; } = new();
    public List<FileWithdrawal> Withdrawn { get; } = [];
    public List<RightsReminder> Reminders { get; } = [];
    public IStorageWithdrawals Storage { get; } = Substitute.For<IStorageWithdrawals>();
    public IPostSource Posts { get; } = Substitute.For<IPostSource>();
    public IGrantStore Grants { get; } = Substitute.For<IGrantStore>();
    public IRepository<FileWithdrawal> WithdrawalRepository { get; } = Substitute.For<IRepository<FileWithdrawal>>();
    public IRepository<RightsReminder> ReminderRepository { get; } = Substitute.For<IRepository<RightsReminder>>();

    public IReadRepository<FileWithdrawal> ReadWithdrawals { get; } = Substitute.For<IReadRepository<FileWithdrawal>>();
    public IReadRepository<RightsReminder> ReadReminders { get; } = Substitute.For<IReadRepository<RightsReminder>>();

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public TakedownFixture()
    {
        WithdrawalRepository.ListAsync(Arg.Any<ISpecification<FileWithdrawal>>(), Arg.Any<CancellationToken>())
            .Returns(c => c.Arg<ISpecification<FileWithdrawal>>().Evaluate(Withdrawn).ToList());
        ReadWithdrawals.ListAsync(Arg.Any<ISpecification<FileWithdrawal>>(), Arg.Any<CancellationToken>())
            .Returns(c => c.Arg<ISpecification<FileWithdrawal>>().Evaluate(Withdrawn).ToList());
        ReadReminders.ListAsync(Arg.Any<ISpecification<RightsReminder>>(), Arg.Any<CancellationToken>())
            .Returns(c => c.Arg<ISpecification<RightsReminder>>().Evaluate(Reminders).ToList());
        WithdrawalRepository.AddAsync(Arg.Any<FileWithdrawal>(), Arg.Any<CancellationToken>())
            .Returns(c => { Withdrawn.Add(c.Arg<FileWithdrawal>()); return c.Arg<FileWithdrawal>(); });
        ReminderRepository.ListAsync(Arg.Any<ISpecification<RightsReminder>>(), Arg.Any<CancellationToken>())
            .Returns(c => c.Arg<ISpecification<RightsReminder>>().Evaluate(Reminders).ToList());
        ReminderRepository.AddRangeAsync(Arg.Any<IEnumerable<RightsReminder>>(), Arg.Any<CancellationToken>())
            .Returns(c => { Reminders.AddRange(c.Arg<IEnumerable<RightsReminder>>()); return c.Arg<IEnumerable<RightsReminder>>(); });
        Storage.WithdrawAsync(Arg.Any<Guid>(), Arg.Any<int?>(), Arg.Any<WithdrawalReason>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(new StorageCall(StorageCallStatus.Done, At: TestClock.Start));
        Grants.ListHoldersAsync(Arg.Any<string>(), Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns([]);
    }

    public void MayTakeDown() =>
        F.Access.HasPermissionAsync(MediaPermissions.Takedown, Arg.Any<CancellationToken>()).Returns(true);

    public void Holders(params string[] users) =>
        Grants.ListHoldersAsync(MediaPermissions.Takedown, Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns([.. users.Select(u => new AccessGrant(Guid.NewGuid(), "t1", u, MediaPermissions.Takedown, AccessScope.Tenant,
                null, null, "standing", TestClock.Start, null))]);

    public MediaItem WithRights(Guid file, DateTimeOffset? expires, string by = "rita")
    {
        var item = F.Known.FirstOrDefault(k => k.Id == file) ?? F.Described(file, "a photo");
        item.SetRights(new MediaRightsValues(RightsLicence.Agency, ExpiresAt: expires), by, TestClock.Start);
        return item;
    }

    public RightsReminders Work => new(ReminderRepository, F.Events, F.Clock);
    public TakedownStates States => new(ReadWithdrawals, ReadReminders, F.Access);

    public WithdrawMediaHandler Withdraw => new(F.Items, WithdrawalRepository, F.Storage, Storage, Work, F.History, F.Access, F.Clock,
        F.Settings, NullLogger<WithdrawMediaHandler>.Instance);

    public WithdrawalEventsHandler Events => new(WithdrawalRepository, F.ReadItems, Work, F.Clock, F.Settings);

    public RightsSweep Sweep => new(F.Items, ReminderRepository, ReadWithdrawals, Work, Grants, Storage, F.History, F.Clock,
        F.Settings, NullLogger<RightsSweep>.Instance);

    public MediaPublishCheck Check => new(F.ReadItems, ReadWithdrawals, F.Storage, Posts, F.Clock);

    public Task EventAsync(string type, Guid file, int? version, DateTimeOffset at) =>
        Events.HandleAsync(new IntegrationEnvelope(Guid.NewGuid(), type, "t1", "", at, "", "storage",
            JsonSerializer.SerializeToElement(new StorageFileWithdrawal("t1", file, version, "legal", at), JsonSerializerOptions.Web)), Ct);

    public void Post(string id, object content, object? translations = null) =>
        Posts.GetAsync(id, Arg.Any<CancellationToken>()).Returns(new SourcePost("Title", "Draft",
            JsonSerializer.SerializeToElement(new { content, style = new { }, children = Array.Empty<object>() }),
            JsonSerializer.SerializeToElement(translations ?? Array.Empty<object>())));
}

public class NewVersionAfterAWithdrawal
{
    [Theory]
    [InlineData(WithdrawalReason.Editorial, 1, false)] // a new upload starts clean
    [InlineData(WithdrawalReason.Editorial, -1, true)] // an upload older than the withdrawal changes nothing
    [InlineData(WithdrawalReason.Legal, 1, true)]
    [InlineData(WithdrawalReason.Rights, 1, true)]
    public async Task EndsOnlyAnEditorialWholeFileWithdrawal(WithdrawalReason reason, int hours, bool stays)
    {
        var t = new TakedownFixture();
        var file = Guid.NewGuid();
        t.Withdrawn.Add(FileWithdrawal.Of(file, null, reason, TestClock.Start));
        var at = TestClock.Start.AddHours(hours);

        await t.Events.HandleAsync(new IntegrationEnvelope(Guid.NewGuid(), MediaEvents.StorageVersioned, "t1", "", at, "", "storage",
            JsonSerializer.SerializeToElement(new StorageItemChanged("file.versioned", file, "File", "x.jpg", null, 2, "ana", at),
                JsonSerializerOptions.Web)), TakedownFixture.Ct);

        t.Withdrawn.Single().Active.ShouldBe(stays);
    }
}

public class WithdrawMediaHandlerHandle
{
    private readonly TakedownFixture _t = new();

    [Fact]
    public async Task NeedsThePermission()
    {
        var file = _t.F.File(MediaFixture.Read);

        var result = await _t.Withdraw.Handle(new WithdrawMediaCommand(file, null, WithdrawalReason.Rights, null), TakedownFixture.Ct);

        result.Status.ShouldBe(ResultStatus.Forbidden);
        await _t.Storage.DidNotReceiveWithAnyArgs().WithdrawAsync(default, default, default, default, TakedownFixture.Ct);
    }

    [Fact]
    public async Task WithdrawsTheWholeFileRecordsItAndClosesReminders()
    {
        _t.MayTakeDown();
        var file = _t.F.File(MediaFixture.Read);
        _t.Reminders.Add(RightsReminder.Raise(file, ReminderKind.Expired, "ana", TestClock.Start, "photo.jpg", TestClock.Start));

        var result = await _t.Withdraw.Handle(new WithdrawMediaCommand(file, null, WithdrawalReason.Legal, " court order "), TakedownFixture.Ct);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Takedown.Withdrawn.ShouldBeTrue();
        await _t.Storage.Received(1).WithdrawAsync(file, null, WithdrawalReason.Legal, "court order", Arg.Any<CancellationToken>());
        _t.Withdrawn.Single().FileVersion.ShouldBe(FileWithdrawal.WholeFile);
        _t.Reminders.Single().Open.ShouldBeFalse();
        _t.F.History.Received(1).Add(Arg.Is<MediaChange>(c => c.Fields.Contains("withdrawn")));
    }

    [Fact]
    public async Task ChangesNothingWhenStorageRefuses()
    {
        _t.MayTakeDown();
        var file = _t.F.File(MediaFixture.Read);
        _t.Storage.WithdrawAsync(file, 1, WithdrawalReason.Editorial, null, Arg.Any<CancellationToken>())
            .Returns(new StorageCall(StorageCallStatus.Forbidden));

        var result = await _t.Withdraw.Handle(new WithdrawMediaCommand(file, 1, WithdrawalReason.Editorial, null), TakedownFixture.Ct);

        result.Status.ShouldBe(ResultStatus.Forbidden);
        _t.Withdrawn.ShouldBeEmpty();
    }
}

public class WithdrawalEventsHandlerHandle
{
    private readonly TakedownFixture _t = new();
    private readonly Guid _file = Guid.NewGuid();

    [Fact]
    public async Task KeepsTheStatusWhateverTheOrderOfEvents()
    {
        await _t.EventAsync(MediaEvents.StorageReinstated, _file, null, TestClock.Start.AddHours(2));
        await _t.EventAsync(MediaEvents.StorageWithdrawn, _file, null, TestClock.Start.AddHours(1));
        _t.Withdrawn.Single().Active.ShouldBeFalse();

        await _t.EventAsync(MediaEvents.StorageWithdrawn, _file, null, TestClock.Start.AddHours(3));
        _t.Withdrawn.Single().Active.ShouldBeTrue();
        _t.Withdrawn.Single().Reason.ShouldBe(WithdrawalReason.Legal);
    }

    [Fact]
    public async Task ReinstatingTheFileLeavesAVersionsOwnWithdrawal()
    {
        await _t.EventAsync(MediaEvents.StorageWithdrawn, _file, 2, TestClock.Start);
        await _t.EventAsync(MediaEvents.StorageWithdrawn, _file, null, TestClock.Start);
        await _t.EventAsync(MediaEvents.StorageReinstated, _file, null, TestClock.Start.AddHours(1));

        _t.Withdrawn.Where(w => w.Active).Single().FileVersion.ShouldBe(2);
    }
}

public class RightsSweepRun
{
    private readonly TakedownFixture _t = new();

    [Fact]
    public async Task WarnsTheRecorderOnceThenTellsTheTakedownHolders()
    {
        var file = _t.F.File(MediaFixture.Read);
        _t.WithRights(file, TestClock.Start.AddDays(10));
        _t.Holders("sam", "lee");

        await _t.Sweep.RunAsync("t1", TakedownFixture.Ct);
        await _t.Sweep.RunAsync("t1", TakedownFixture.Ct);

        _t.Reminders.Single().UserId.ShouldBe("rita");
        _t.F.Events.Received(1).Publish("media.work-item-assigned.v1", Arg.Any<WorkItemAssigned>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>());

        _t.F.Clock.Advance(TimeSpan.FromDays(11));
        await _t.Sweep.RunAsync("t1", TakedownFixture.Ct);

        _t.Reminders.Single(r => r.Kind == ReminderKind.Expiring).Open.ShouldBeFalse();
        _t.Reminders.Where(r => r.Kind == ReminderKind.Expired && r.Open).Select(r => r.UserId).ShouldBe(["sam", "lee"], ignoreOrder: true);
        await _t.Storage.DidNotReceiveWithAnyArgs().WithdrawAsync(default, default, default, default, TakedownFixture.Ct);
    }

    [Fact]
    public async Task WithdrawsOnceForATenantThatAskedForIt()
    {
        var file = _t.F.File(MediaFixture.Read);
        var item = _t.WithRights(file, TestClock.Start.AddHours(1));
        _t.F.Settings.Value.Tenants["t1"] = new MediaTenantOptions { AutoWithdrawOnExpiry = true };
        _t.F.Clock.Advance(TimeSpan.FromDays(1));

        await _t.Sweep.RunAsync("t2", TakedownFixture.Ct);
        await _t.Storage.DidNotReceiveWithAnyArgs().WithdrawAsync(default, default, default, default, TakedownFixture.Ct);
        await _t.Sweep.RunAsync("t1", TakedownFixture.Ct);
        await _t.Sweep.RunAsync("t1", TakedownFixture.Ct);

        await _t.Storage.Received(1).WithdrawAsync(file, null, WithdrawalReason.Rights, Arg.Any<string?>(), Arg.Any<CancellationToken>());
        item.AutoWithdrawnFor.ShouldBe(item.RightsExpireAt);
        // The event of that withdrawal leaves the "ended" reminder for someone to see.
        await _t.EventAsync(MediaEvents.StorageWithdrawn, file, null, _t.F.Clock.Now);
        _t.Reminders.Single(r => r.Kind == ReminderKind.Expired).Open.ShouldBeTrue();
    }
}

public class MediaPublishCheckCheck
{
    private readonly TakedownFixture _t = new();
    private static readonly PublishCheckRequest Request = new("42", 1, ["ar"]);

    [Fact]
    public async Task PassesWithoutReadingWhenNothingIsRestricted()
    {
        (await _t.Check.CheckAsync(Request, TakedownFixture.Ct)).Passed.ShouldBeTrue();
        await _t.Posts.DidNotReceiveWithAnyArgs().GetAsync(default!, TakedownFixture.Ct);
    }

    [Fact]
    public async Task RefusesWithdrawnAndExpiredFiles()
    {
        var gone = _t.F.File(MediaFixture.Read);
        var ended = _t.F.File(MediaFixture.Read, "old.jpg");
        _t.Withdrawn.Add(FileWithdrawal.Of(gone, null, WithdrawalReason.Legal, TestClock.Start));
        _t.WithRights(ended, TestClock.Start);
        _t.Post("42", new { image = gone.ToString(), body = $"<img src=\"/api/storage/public/{ended}\">" });

        var result = await _t.Check.CheckAsync(Request, TakedownFixture.Ct);

        result.Passed.ShouldBeFalse();
        result.Findings.Select(f => f.Rule).ShouldBe([MediaPublishCheck.WithdrawnRule, MediaPublishCheck.ExpiredRule], ignoreOrder: true);
    }

    [Fact]
    public async Task AWithdrawnVersionBlocksOnlyWhileItIsCurrentAndAPlaceholderNever()
    {
        var file = _t.F.File(MediaFixture.Read); // current version 2
        var gone = _t.F.File(MediaFixture.Read);
        _t.Withdrawn.Add(FileWithdrawal.Of(file, 1, WithdrawalReason.Editorial, TestClock.Start));
        _t.Withdrawn.Add(FileWithdrawal.Of(gone, null, WithdrawalReason.Editorial, TestClock.Start));
        _t.Post("42", new { image = file.ToString(), old = new { withdrawn = new { reason = "legal" }, itemId = gone.ToString() } });

        (await _t.Check.CheckAsync(Request, TakedownFixture.Ct)).Passed.ShouldBeTrue();
    }

    [Fact]
    public async Task DoesNotPassUncheckedAndSpeaksArabic()
    {
        var gone = _t.F.File(MediaFixture.Read);
        _t.Withdrawn.Add(FileWithdrawal.Of(gone, null, WithdrawalReason.Rights, TestClock.Start));
        await Should.ThrowAsync<InvalidOperationException>(() => _t.Check.CheckAsync(Request, TakedownFixture.Ct));

        _t.Post("42", new { image = gone.ToString() });
        var before = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo("ar");
        try { (await _t.Check.CheckAsync(Request, TakedownFixture.Ct)).Findings.Single().Message.ShouldContain("محجوب"); }
        finally { CultureInfo.CurrentUICulture = before; }
    }
}

public class SearchWithdrawn
{
    [Fact]
    public async Task ListsOnlyWithdrawnOrLeavesOutWhatIsWithdrawnNow()
    {
        var t = new TakedownFixture();
        var fine = t.F.File(MediaFixture.Read, "fine.jpg");
        var gone = t.F.File(MediaFixture.Read, "gone.jpg");
        var oldVersion = t.F.File(MediaFixture.Read, "versions.jpg");
        var currentGone = t.F.File(MediaFixture.Read, "current.jpg");
        foreach (var id in (Guid[])[fine, gone, oldVersion, currentGone]) t.F.Described(id, "x");
        t.Withdrawn.Add(FileWithdrawal.Of(gone, null, WithdrawalReason.Legal, TestClock.Start));
        t.Withdrawn.Add(FileWithdrawal.Of(oldVersion, 1, WithdrawalReason.Editorial, TestClock.Start));
        t.Withdrawn.Add(FileWithdrawal.Of(currentGone, 2, WithdrawalReason.Editorial, TestClock.Start));
        var search = new SearchMediaHandler(t.F.ReadItems, t.F.Storage, t.F.Concepts, t.F.Settings, t.F.Access, t.F.Clock, t.States);

        var offered = (await search.Handle(new SearchMediaQuery(Withdrawn: false), TakedownFixture.Ct)).Value;
        var withdrawn = (await search.Handle(new SearchMediaQuery(Withdrawn: true), TakedownFixture.Ct)).Value;

        offered.Items.Select(i => i.FileId).ShouldBe([fine, oldVersion], ignoreOrder: true);
        withdrawn.Items.Select(i => i.FileId).ShouldBe([gone, oldVersion, currentGone], ignoreOrder: true);
        withdrawn.Items.Single(i => i.FileId == gone).Takedown.Withdrawn.ShouldBeTrue();
    }
}
