namespace soft.square.net.WebApi.Modules.Media.Core.MediaAggregate;

/// <summary>A media item's texts in one language. Every field is optional; a blank one is stored as null.</summary>
public sealed class MediaText
{
    public const int DescriptionLength = 2000;
    public const int AltTextLength = 250;
    public const int CaptionLength = 500;
    public const int CreditLength = 200;

    private MediaText() { } // EF Core

    public int Id { get; private set; }
    public string Language { get; private set; } = "";
    /// <summary>What the file is and shows, for search and for people choosing it.</summary>
    public string? Description { get; private set; }
    /// <summary>What an image shows, for screen readers (the default a post's image block inherits).</summary>
    public string? AltText { get; private set; }
    /// <summary>The default caption under the image in a post.</summary>
    public string? Caption { get; private set; }
    /// <summary>The default credit line (photographer, agency).</summary>
    public string? Credit { get; private set; }

    public bool IsEmpty => Description is null && AltText is null && Caption is null && Credit is null;

    public static MediaText Of(string language, MediaTextValues? values)
    {
        var text = new MediaText
        {
            Language = language,
            Description = Checked(values?.Description, DescriptionLength, "A description"),
            AltText = Checked(values?.AltText, AltTextLength, "Alt text"),
            Caption = Checked(values?.Caption, CaptionLength, "A caption"),
            Credit = Checked(values?.Credit, CreditLength, "A credit"),
        };
        return text;
    }

    /// <summary>The fields that differ (description, alt, caption, credit).</summary>
    public static IEnumerable<string> Differences(MediaText? a, MediaText b)
    {
        if (a?.Description != b.Description) yield return "description";
        if (a?.AltText != b.AltText) yield return "alt";
        if (a?.Caption != b.Caption) yield return "caption";
        if (a?.Credit != b.Credit) yield return "credit";
    }

    private static string? Checked(string? value, int max, string what)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        if (trimmed.Length > max) throw new DomainException($"{what} is at most {max} characters.");
        return trimmed;
    }
}

/// <summary>A Keywords concept a media item is about, with a snapshot of its names.</summary>
public sealed class MediaKeyword
{
    public const int NameLength = 200;

    private MediaKeyword() { } // EF Core

    public MediaKeyword(int conceptId, string? nameAr, string? nameEn)
    {
        ConceptId = conceptId;
        Rename(nameAr, nameEn);
    }

    public int Id { get; private set; }
    public int ConceptId { get; private set; }
    public string? NameAr { get; private set; }
    public string? NameEn { get; private set; }

    /// <summary>The name in a language, else the other one, else the id.</summary>
    public string NameIn(string language) =>
        (language == "ar" ? NameAr ?? NameEn : NameEn ?? NameAr) ?? $"#{ConceptId}";

    internal void Rename(string? nameAr, string? nameEn)
    {
        NameAr = MediaItem.Trim(nameAr, NameLength) ?? NameAr;
        NameEn = MediaItem.Trim(nameEn, NameLength) ?? NameEn;
    }
}
