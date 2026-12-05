using System.Text.Json.Serialization;

namespace soft.square.net.WebApi.Modules.Media.Core.MediaAggregate;

/// <summary>What kind of file a media item is, from its content type (a search filter).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<MediaKind>))]
public enum MediaKind
{
    Other,
    Image,
    Video,
    Audio,
    Document
}

/// <summary>
/// What the newsroom knows about one Storage file: descriptions, alt text, captions and credits per language, and the
/// Keywords concepts it is about. Its id <b>is</b> the Storage file id (a file has at most one media item; the bytes,
/// versions and access stay in Storage). A short copy of the file's facts (<see cref="FileName"/>, type, size,
/// uploader) is kept for search filters and refreshed whenever the item is read or changed through the API.
/// <list type="bullet">
/// <item>Texts are per language (<see cref="Languages"/>); an empty value is "not described", never a copy of the
/// other language. Alt text is separate from the description: it says what an image shows, for screen readers.</item>
/// <item>Keywords are concept ids of Module.Keywords, with a snapshot of their Arabic and English names (for search
/// and the details pane); the id is what counts.</item>
/// <item>Rights (<see cref="Licence"/>, holder, source, credit, restrictions, validity) say under what terms the file
/// may be used; only people with <c>media.rights</c> change them. <see cref="RightsLicence.Unknown"/> with no dates is
/// "nobody recorded it". <see cref="RightsExpireAt"/> is the first instant the file may no longer be used, the date
/// expiry warnings and takedowns are scheduled from.</item>
/// <item>Every change bumps <see cref="Version"/> (a concurrency token) and leaves a <see cref="MediaChange"/>.</item>
/// </list>
/// </summary>
public sealed class MediaItem : AggregateRoot<Guid>, ITenantOwned
{
    public const int FileNameLength = 260;
    public const int ContentTypeLength = 200;
    public const int UserIdLength = 128;
    public const int SearchKeyLength = 2000;
    public const int DetailsLength = 2000;
    public const int MaxKeywords = 50;

    /// <summary>The languages a media item is described in; Arabic first (the platform's default).</summary>
    public static readonly IReadOnlyList<string> Languages = ["ar", "en"];

    private readonly List<MediaText> _texts = [];
    private readonly List<MediaKeyword> _keywords = [];

    private MediaItem() { } // EF Core

    public string TenantId { get; set; } = "";
    public string FileName { get; private set; } = "";
    public string? ContentType { get; private set; }
    public MediaKind Kind { get; private set; }
    public long Size { get; private set; }
    public Guid? FolderId { get; private set; }
    public string UploadedBy { get; private set; } = "";
    public DateTimeOffset UploadedAt { get; private set; }
    /// <summary>The file is in Storage's recycle bin (or gone): left out of search.</summary>
    public bool FileDeleted { get; private set; }

    public IReadOnlyList<MediaText> Texts => _texts;
    public IReadOnlyList<MediaKeyword> Keywords => _keywords;

    /// <summary>Under what terms the file may be used; <see cref="RightsLicence.Unknown"/> until someone records it.</summary>
    public RightsLicence Licence { get; private set; }
    /// <summary>Free text about the licence (contract number, CC version, what "Other" means).</summary>
    public string? LicenceNote { get; private set; }
    /// <summary>Who holds the rights (photographer, agency, archive).</summary>
    public string? RightsHolder { get; private set; }
    /// <summary>Where the file came from (agency, feed, contributor).</summary>
    public string? RightsSource { get; private set; }
    /// <summary>The credit must be shown wherever the file is published; null: not recorded.</summary>
    public bool? CreditRequired { get; private set; }
    /// <summary>What the file may not be used for (regions, platforms, number of uses, embargo).</summary>
    public string? UsageRestrictions { get; private set; }
    /// <summary>The first instant the file may be used; null: from the start.</summary>
    public DateTimeOffset? RightsValidFrom { get; private set; }
    /// <summary>The first instant the file may no longer be used; null: no expiry recorded.</summary>
    public DateTimeOffset? RightsExpireAt { get; private set; }
    /// <summary>Who last changed the rights: who is reminded before they end.</summary>
    public string? RightsBy { get; private set; }
    /// <summary>The end of rights the file was automatically withdrawn for, so a person's reinstatement stays.</summary>
    public DateTimeOffset? AutoWithdrawnFor { get; private set; }

    /// <summary>The rights as values (to compare and to answer).</summary>
    public MediaRightsValues Rights => new(Licence, LicenceNote, RightsHolder, RightsSource, CreditRequired, UsageRestrictions, RightsValidFrom, RightsExpireAt);

    /// <summary>Every text, keyword name and the file name, normalised (<see cref="SearchText"/>): what search matches.</summary>
    public string SearchKey { get; private set; } = "";
    /// <summary>The details pane's rows, as JSON, in Arabic and in English (<see cref="MediaDetails"/>).</summary>
    public string DetailsAr { get; private set; } = "[]";
    public string DetailsEn { get; private set; } = "[]";

    public DateTimeOffset CreatedAt { get; private set; }
    public string CreatedBy { get; private set; } = "";
    public DateTimeOffset UpdatedAt { get; private set; }
    public string UpdatedBy { get; private set; } = "";
    public int Version { get; private set; }

    public MediaText? TextIn(string language) => _texts.FirstOrDefault(t => t.Language == language);

    public static MediaItem Create(FileFacts file, string by, DateTimeOffset now)
    {
        if (file.Id == Guid.Empty) throw new DomainException("A media item needs its file.");
        if (string.IsNullOrWhiteSpace(by)) throw new DomainException("A media item needs who described it.");
        var item = new MediaItem { Id = file.Id, CreatedAt = now, CreatedBy = by, UpdatedAt = now, UpdatedBy = by };
        item.SyncFile(file);
        return item;
    }

    /// <summary>Takes Storage's current facts about the file; true when anything changed.</summary>
    public bool SyncFile(FileFacts file)
    {
        if (file.Id != Id && Id != Guid.Empty) throw new DomainException("Those are another file's facts.");
        var name = Trim(file.Name, FileNameLength) ?? "";
        var type = Trim(file.ContentType, ContentTypeLength);
        var changed = name != FileName || type != ContentType || file.Size != Size || file.FolderId != FolderId
                      || file.UploadedBy != UploadedBy || file.UploadedAt != UploadedAt || FileDeleted;
        FileName = name;
        ContentType = type;
        Kind = KindOf(type, name);
        Size = file.Size;
        FolderId = file.FolderId;
        UploadedBy = Trim(file.UploadedBy, UserIdLength) ?? "";
        UploadedAt = file.UploadedAt;
        FileDeleted = false;
        if (changed) Refresh();
        return changed;
    }

    /// <summary>The file was withdrawn automatically because the rights ending now ended.</summary>
    public void MarkAutoWithdrawn() => AutoWithdrawnFor = RightsExpireAt;

    /// <summary>Storage deleted the file (recycle bin or purge): it stays described, out of search.</summary>
    public void MarkFileDeleted() => FileDeleted = true;

    /// <summary>Storage restored the file from the recycle bin: back in search.</summary>
    public void MarkFileRestored() => FileDeleted = false;

    /// <summary>
    /// Replaces the texts and the keywords with what the editor saved. Returns what changed (empty: nothing, and the
    /// version stays).
    /// </summary>
    public IReadOnlyList<string> Describe(IEnumerable<MediaTextValues> texts, IEnumerable<KeywordValues> keywords, string by, DateTimeOffset now)
    {
        var changes = new List<string>();
        var given = (texts ?? []).ToList();
        foreach (var values in given)
        {
            if (!Languages.Contains(values.Language)) throw new DomainException($"Describe a file in {string.Join(" or ", Languages)}.");
        }
        if (given.GroupBy(t => t.Language).Any(g => g.Count() > 1)) throw new DomainException("One set of texts per language.");

        foreach (var language in Languages)
        {
            var next = MediaText.Of(language, given.FirstOrDefault(t => t.Language == language));
            var current = TextIn(language);
            foreach (var field in MediaText.Differences(current, next)) changes.Add($"{field}:{language}");
            if (current is not null) _texts.Remove(current);
            if (!next.IsEmpty) _texts.Add(next);
        }

        changes.AddRange(SetKeywords(keywords ?? []));
        if (changes.Count == 0) return [];
        Touch(by, now);
        return changes;
    }

    /// <summary>Adds and removes keywords, keeping the others (bulk tagging). Returns what changed.</summary>
    public IReadOnlyList<string> ChangeKeywords(IEnumerable<KeywordValues> add, IEnumerable<int> remove, string by, DateTimeOffset now)
    {
        var removing = (remove ?? []).ToHashSet();
        var next = _keywords.Where(k => !removing.Contains(k.ConceptId))
            .Select(k => new KeywordValues(k.ConceptId, k.NameAr, k.NameEn))
            .Concat((add ?? []).Where(a => !removing.Contains(a.ConceptId)))
            .ToList();
        var changes = SetKeywords(next);
        if (changes.Count == 0) return [];
        Touch(by, now);
        return changes;
    }

    /// <summary>
    /// Replaces the rights with what a rights manager saved. Returns what changed (empty: nothing, and the version stays).
    /// </summary>
    public IReadOnlyList<string> SetRights(MediaRightsValues values, string by, DateTimeOffset now)
    {
        var next = MediaRights.Checked(values);
        var changes = MediaRights.Differences(Rights, next).ToList();
        if (changes.Count == 0) return [];
        Licence = next.Licence;
        LicenceNote = next.LicenceNote;
        RightsHolder = next.Holder;
        RightsSource = next.Source;
        CreditRequired = next.CreditRequired;
        UsageRestrictions = next.Restrictions;
        RightsValidFrom = next.ValidFrom;
        RightsExpireAt = next.ExpiresAt;
        Touch(by, now);
        RightsBy = by;
        return changes;
    }

    private List<string> SetKeywords(IEnumerable<KeywordValues> keywords)
    {
        var next = keywords.Where(k => k.ConceptId > 0).GroupBy(k => k.ConceptId).Select(g => g.First()).ToList();
        if (next.Count > MaxKeywords) throw new DomainException($"At most {MaxKeywords} keywords per file.");
        var changes = new List<string>();
        foreach (var gone in _keywords.Where(k => next.All(n => n.ConceptId != k.ConceptId)).ToList())
        {
            _keywords.Remove(gone);
            changes.Add($"keyword-removed:{gone.ConceptId}");
        }
        foreach (var values in next)
        {
            var kept = _keywords.FirstOrDefault(k => k.ConceptId == values.ConceptId);
            if (kept is null)
            {
                _keywords.Add(new MediaKeyword(values.ConceptId, values.NameAr, values.NameEn));
                changes.Add($"keyword-added:{values.ConceptId}");
            }
            else kept.Rename(values.NameAr, values.NameEn); // a newer snapshot of the names is not a change
        }
        return changes;
    }

    private void Touch(string by, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(by)) throw new DomainException("A change needs who made it.");
        UpdatedAt = now;
        UpdatedBy = by;
        Version++;
        Refresh();
    }

    /// <summary>Recomputes what is derived from the texts, the keywords and the file name.</summary>
    private void Refresh()
    {
        var parts = new List<string?> { FileName };
        foreach (var text in _texts) parts.AddRange([text.Description, text.AltText, text.Caption, text.Credit]);
        foreach (var keyword in _keywords) parts.AddRange([keyword.NameAr, keyword.NameEn]);
        parts.AddRange([RightsHolder, RightsSource]);
        SearchKey = SearchText.Key(parts, SearchKeyLength);
        DetailsAr = MediaDetails.Json(this, "ar", DetailsLength);
        DetailsEn = MediaDetails.Json(this, "en", DetailsLength);
    }

    public static MediaKind KindOf(string? contentType, string? name)
    {
        var type = (contentType ?? "").ToLowerInvariant();
        if (type.StartsWith("image/", StringComparison.Ordinal)) return MediaKind.Image;
        if (type.StartsWith("video/", StringComparison.Ordinal)) return MediaKind.Video;
        if (type.StartsWith("audio/", StringComparison.Ordinal)) return MediaKind.Audio;
        var extension = Path.GetExtension(name ?? "").ToLowerInvariant();
        if (type is "application/pdf" or "text/plain" or "application/rtf" || type.Contains("officedocument", StringComparison.Ordinal)
            || type.Contains("opendocument", StringComparison.Ordinal) || type is "application/msword" or "application/vnd.ms-excel" or "application/vnd.ms-powerpoint"
            || extension is ".pdf" or ".doc" or ".docx" or ".xls" or ".xlsx" or ".ppt" or ".pptx" or ".odt" or ".ods" or ".odp" or ".txt" or ".rtf")
            return MediaKind.Document;
        return MediaKind.Other;
    }

    internal static string? Trim(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..max];
    }
}

/// <summary>Storage's facts about a file, as the media item keeps them.</summary>
public sealed record FileFacts(Guid Id, string Name, string? ContentType, long Size, Guid? FolderId, string UploadedBy, DateTimeOffset UploadedAt);

/// <summary>The texts of one language as an editor saves them.</summary>
public sealed record MediaTextValues(string Language, string? Description, string? AltText, string? Caption, string? Credit);

/// <summary>A keyword as saved: the concept id and its names (a snapshot from Keywords).</summary>
public sealed record KeywordValues(int ConceptId, string? NameAr, string? NameEn);
