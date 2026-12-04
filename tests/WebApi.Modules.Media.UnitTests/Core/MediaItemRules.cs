using soft.square.net.WebApi.Modules.Media.Core.MediaAggregate;

namespace soft.square.net.WebApi.Modules.Media.UnitTests.Core;

public class MediaItemRules
{
    private static readonly DateTimeOffset Now = TestClock.Start;
    private static readonly FileFacts Photo = new(Guid.NewGuid(), "cairo-tower.jpg", "image/jpeg", 2048, Guid.NewGuid(), "uploader", Now);

    private static MediaItem New() => MediaItem.Create(Photo, "ana", Now);

    [Fact]
    public void KnowsTheKindFromTheContentType()
    {
        MediaItem.KindOf("image/png", "a.png").ShouldBe(MediaKind.Image);
        MediaItem.KindOf("video/mp4", "a.mp4").ShouldBe(MediaKind.Video);
        MediaItem.KindOf("application/pdf", "a.pdf").ShouldBe(MediaKind.Document);
        MediaItem.KindOf(null, "report.docx").ShouldBe(MediaKind.Document);
        MediaItem.KindOf("application/zip", "a.zip").ShouldBe(MediaKind.Other);
        New().Kind.ShouldBe(MediaKind.Image);
    }

    [Fact]
    public void DescribesPerLanguageAndKeepsAltTextApart()
    {
        var item = New();
        var changes = item.Describe(
            [new("ar", "برج القاهرة ليلًا", "برج مضاء", null, "وكالة"), new("en", "Cairo Tower at night", null, " ", null)],
            [new(12, "القاهرة", "Cairo")], "ana", Now);

        changes.ShouldBe(["description:ar", "alt:ar", "credit:ar", "description:en", "keyword-added:12"], ignoreOrder: true);
        item.Version.ShouldBe(1);
        item.TextIn("ar")!.AltText.ShouldBe("برج مضاء");
        item.TextIn("en")!.Caption.ShouldBeNull(); // blank is "not described"
        item.TextIn("en")!.AltText.ShouldBeNull(); // never copied from Arabic
    }

    [Fact]
    public void SavingTheSameAgainChangesNothing()
    {
        var item = New();
        item.Describe([new("en", "Tower", null, null, null)], [new(1, null, "Cairo")], "ana", Now);

        item.Describe([new("en", "Tower", null, null, null)], [new(1, "القاهرة", "Cairo")], "bob", Now).ShouldBeEmpty();
        item.Version.ShouldBe(1);
        item.UpdatedBy.ShouldBe("ana");
        item.Keywords.Single().NameAr.ShouldBe("القاهرة"); // a newer snapshot of the names is kept, silently
    }

    [Fact]
    public void RefusesOtherLanguagesTooLongTextsAndTooManyKeywords()
    {
        var item = New();
        Should.Throw<DomainException>(() => item.Describe([new("fr", "Tour", null, null, null)], [], "ana", Now));
        Should.Throw<DomainException>(() => item.Describe([new("en", null, new string('a', MediaText.AltTextLength + 1), null, null)], [], "ana", Now));
        Should.Throw<DomainException>(() => item.Describe([], Enumerable.Range(1, MediaItem.MaxKeywords + 1).Select(i => new KeywordValues(i, null, null)), "ana", Now));
    }

    [Fact]
    public void BulkKeywordsAddAndRemoveKeepingTheRest()
    {
        var item = New();
        item.Describe([new("ar", "وصف", null, null, null)], [new(1, null, "One"), new(2, null, "Two")], "ana", Now);

        var changes = item.ChangeKeywords([new(3, null, "Three"), new(1, null, "One")], [2], "bob", Now);

        changes.ShouldBe(["keyword-removed:2", "keyword-added:3"], ignoreOrder: true);
        item.Keywords.Select(k => k.ConceptId).ShouldBe([1, 3], ignoreOrder: true);
        item.TextIn("ar")!.Description.ShouldBe("وصف");
        item.Version.ShouldBe(2);
    }

    [Fact]
    public void SearchKeyFoldsArabicAndHoldsEveryText()
    {
        var item = New();
        item.Describe([new("ar", "أطفال يلعبون في الإسكندرية", null, null, null)], [new(5, "مِصر", "Egypt")], "ana", Now);

        item.SearchKey.ShouldContain("اطفال");
        item.SearchKey.ShouldContain("الاسكندرية");
        item.SearchKey.ShouldContain("مصر"); // diacritics gone
        item.SearchKey.ShouldContain("egypt");
        item.SearchKey.ShouldContain("cairo tower jpg");
        SearchText.Words("  الإسكندريّة ،Egypt!").ShouldBe(["الاسكندرية", "egypt"]);
    }

    [Fact]
    public void DetailsRowsFallBackToTheOtherLanguage()
    {
        var item = New();
        item.Describe([new("en", "Cairo Tower", null, "At night", null)], [new(1, "القاهرة", "Cairo")], "ana", Now);

        var ar = MediaDetails.Rows(item, "ar");
        ar.ShouldContain(("الوصف", "Cairo Tower"));
        ar.ShouldContain(("الكلمات المفتاحية", "القاهرة"));
        item.DetailsEn.ShouldContain("\"label\":\"Caption\"");
    }

    [Fact]
    public void ADeletedFileLeavesSearchUntilRestoredOrSynced()
    {
        var item = New();
        item.MarkFileDeleted();
        item.FileDeleted.ShouldBeTrue();
        item.MarkFileRestored();
        item.FileDeleted.ShouldBeFalse();
        item.SyncFile(Photo with { Name = "renamed.jpg" }).ShouldBeTrue();
        item.FileName.ShouldBe("renamed.jpg");
        item.SyncFile(Photo with { Name = "renamed.jpg" }).ShouldBeFalse();
    }
}
