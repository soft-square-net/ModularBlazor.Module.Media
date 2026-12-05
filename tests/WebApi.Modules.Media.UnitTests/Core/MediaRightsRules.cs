using soft.square.net.WebApi.Modules.Media.Core.MediaAggregate;

namespace soft.square.net.WebApi.Modules.Media.UnitTests.Core;

public class MediaRightsRules
{
    private static readonly DateTimeOffset Now = TestClock.Start;
    private static readonly TimeSpan Month = TimeSpan.FromDays(30);
    private static readonly FileFacts Photo = new(Guid.NewGuid(), "afp-cairo.jpg", "image/jpeg", 2048, null, "uploader", Now);

    private static MediaItem New() => MediaItem.Create(Photo, "ana", Now);

    [Fact]
    public void ANewItemHasUnknownRights()
    {
        var item = New();
        item.Licence.ShouldBe(RightsLicence.Unknown);
        item.RightsExpireAt.ShouldBeNull();
        MediaRights.StateAt(item, Now, Month).ShouldBe(RightsState.Unknown);
    }

    [Fact]
    public void SetsRightsTrimsTextsAndListsWhatChanged()
    {
        var item = New();
        var changes = item.SetRights(new(RightsLicence.Agency, " contract 42 ", "AFP", "AFP wire", true, "  ", null, Now.AddDays(90)), "rights", Now);

        changes.ShouldBe(["licence", "licence-note", "rights-holder", "rights-source", "credit-required", "expires"]);
        item.LicenceNote.ShouldBe("contract 42");
        item.UsageRestrictions.ShouldBeNull();
        item.Version.ShouldBe(1);
        item.UpdatedBy.ShouldBe("rights");
        item.SearchKey.ShouldContain("afp");
    }

    [Fact]
    public void SavingTheSameRightsChangesNothing()
    {
        var item = New();
        var rights = new MediaRightsValues(RightsLicence.CcBy, Holder: "Ana");
        item.SetRights(rights, "rights", Now);

        item.SetRights(rights, "rights", Now.AddHours(1)).ShouldBeEmpty();
        item.Version.ShouldBe(1);
    }

    [Fact]
    public void RefusesRightsThatEndBeforeTheyStartAndOverlongTexts()
    {
        var item = New();
        Should.Throw<DomainException>(() => item.SetRights(new(RightsLicence.Licensed, ValidFrom: Now, ExpiresAt: Now), "r", Now));
        Should.Throw<DomainException>(() => item.SetRights(new(RightsLicence.Own, Holder: new string('x', MediaRights.HolderLength + 1)), "r", Now));
        Should.Throw<DomainException>(() => item.SetRights(new((RightsLicence)99), "r", Now));
        item.Version.ShouldBe(0);
    }

    [Theory]
    [InlineData(RightsLicence.Own, null, null, RightsState.Valid)]
    [InlineData(RightsLicence.Unknown, null, null, RightsState.Unknown)]
    [InlineData(RightsLicence.Agency, null, 10, RightsState.Expiring)]
    [InlineData(RightsLicence.Agency, null, 30, RightsState.Expiring)]
    [InlineData(RightsLicence.Agency, null, 31, RightsState.Valid)]
    [InlineData(RightsLicence.Unknown, null, 5, RightsState.Expiring)]
    [InlineData(RightsLicence.Agency, null, 0, RightsState.Expired)]
    [InlineData(RightsLicence.Agency, null, -3, RightsState.Expired)]
    [InlineData(RightsLicence.Licensed, 2, 60, RightsState.NotYetValid)]
    [InlineData(RightsLicence.Licensed, 2, -1, RightsState.Expired)]
    public void KnowsTheStateAtAMoment(RightsLicence licence, int? startsInDays, int? endsInDays, RightsState expected)
    {
        DateTimeOffset? from = startsInDays is { } s ? Now.AddDays(s) : null;
        DateTimeOffset? to = endsInDays is { } e ? Now.AddDays(e) : null;
        MediaRights.StateAt(licence, from, to, Now, Month).ShouldBe(expected);
    }

    [Fact]
    public void TheDetailsPaneShowsLicenceHolderAndEnd()
    {
        var item = New();
        item.SetRights(new(RightsLicence.Agency, Holder: "AFP", ExpiresAt: new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero)), "r", Now);

        MediaDetails.Rows(item, "ar").ShouldContain(("الترخيص", "وكالة"));
        item.DetailsEn.ShouldContain("Agency");
        item.DetailsEn.ShouldContain("Rights holder");
        item.DetailsEn.ShouldContain("2027-01-01 00:00 UTC");
    }
}
