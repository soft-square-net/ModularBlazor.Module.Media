using soft.square.net.WebApi.Modules.Media.Core.MediaAggregate;
using soft.square.net.WebApi.Modules.Media.UseCases.Takedown;

namespace soft.square.net.WebApi.Modules.Media.UseCases.Media;

public sealed record MediaTextDto(string Language, string? Description, string? AltText, string? Caption, string? Credit);

public sealed record MediaKeywordDto(int ConceptId, string? NameAr, string? NameEn);

/// <summary>
/// A file's rights and where they stand now. <see cref="ExpiresAt"/> is the first instant the file may no longer be
/// used; <see cref="DaysLeft"/> counts whole days until then (0 on the last day, negative once expired), null without an
/// expiry. <see cref="CanManage"/>: the caller holds <c>media.rights</c>.
/// </summary>
public sealed record MediaRightsDto(
    RightsLicence Licence,
    string? LicenceNote,
    string? Holder,
    string? Source,
    bool? CreditRequired,
    string? Restrictions,
    DateTimeOffset? ValidFrom,
    DateTimeOffset? ExpiresAt,
    RightsState State,
    int? DaysLeft,
    bool CanManage)
{
    public static MediaRightsDto From(MediaRightsValues rights, RightsView view)
    {
        var state = MediaRights.StateAt(rights.Licence, rights.ValidFrom, rights.ExpiresAt, view.Now, view.Warning);
        int? days = rights.ExpiresAt is { } end ? (int)Math.Floor((end - view.Now).TotalDays) : null;
        return new(rights.Licence, rights.LicenceNote, rights.Holder, rights.Source, rights.CreditRequired, rights.Restrictions,
            rights.ValidFrom, rights.ExpiresAt, state, days, view.CanManage);
    }
}

/// <summary>How rights are shown in one answer: the moment, the warning period and whether the caller manages rights.</summary>
public sealed record RightsView(DateTimeOffset Now, TimeSpan Warning, bool CanManage)
{
    /// <summary>The caller holds <c>media.takedown</c>.</summary>
    public bool CanTakedown { get; init; }

    public static async Task<RightsView> ForAsync(IAccessScopes access, TimeProvider clock, MediaOptions options, CancellationToken ct)
    {
        var signedIn = access.UserId is { Length: > 0 };
        return new(clock.GetUtcNow(), TimeSpan.FromDays(Math.Clamp(options.RightsWarningDays, 0, 3650)),
            signedIn && await access.HasPermissionAsync(MediaPermissions.Rights, ct))
        {
            CanTakedown = signedIn && await access.HasPermissionAsync(MediaPermissions.Takedown, ct),
        };
    }
}

/// <summary>
/// A file and what Media knows about it. <see cref="Version"/> 0: not described yet (no texts, no keywords).
/// <see cref="CanEdit"/>: the caller holds Write extended attributes on the file. From Storage, at the time of the
/// request: <see cref="FileVersion"/>, <see cref="Scan"/> (a file that is not "Clean" cannot be opened or picked),
/// <see cref="PublicPath"/> (relative to the gateway, in a public folder only) and <see cref="ThumbnailUrl"/>
/// (short-lived). <see cref="Rights"/>: the file's rights (Unknown until someone records them).
/// </summary>
public sealed record MediaDto(
    Guid FileId,
    string FileName,
    string? ContentType,
    MediaKind Kind,
    long Size,
    Guid? FolderId,
    string UploadedBy,
    DateTimeOffset UploadedAt,
    IReadOnlyList<MediaTextDto> Texts,
    IReadOnlyList<MediaKeywordDto> Keywords,
    int Version,
    DateTimeOffset? UpdatedAt,
    string? UpdatedBy,
    bool CanEdit)
{
    public int FileVersion { get; init; }
    public string? Scan { get; init; }
    public string? PublicPath { get; init; }
    public string? ThumbnailUrl { get; init; }
    public MediaRightsDto Rights { get; init; } = new(RightsLicence.Unknown, null, null, null, null, null, null, null, RightsState.Unknown, null, false);
    /// <summary>Whether the file is withdrawn (filled by reading and searching).</summary>
    public MediaTakedownDto Takedown { get; init; } = MediaTakedownDto.None;

    /// <summary>With what Storage says about the file now.</summary>
    public MediaDto With(StorageFile file) => this with
    {
        FileVersion = file.FileVersion, Scan = file.Scan, PublicPath = file.PublicPath, ThumbnailUrl = file.ThumbnailUrl,
    };

    public static MediaDto From(MediaItem item, bool canEdit, RightsView rights) => new(
        item.Id, item.FileName, item.ContentType, item.Kind, item.Size, item.FolderId, item.UploadedBy, item.UploadedAt,
        [.. MediaItem.Languages.Select(item.TextIn).OfType<MediaText>().Select(t => new MediaTextDto(t.Language, t.Description, t.AltText, t.Caption, t.Credit))],
        [.. item.Keywords.Select(k => new MediaKeywordDto(k.ConceptId, k.NameAr, k.NameEn))],
        item.Version, item.UpdatedAt, item.UpdatedBy, canEdit)
    {
        Rights = MediaRightsDto.From(item.Rights, rights),
    };

    /// <summary>A file nobody described yet (its rights unknown).</summary>
    public static MediaDto Blank(StorageFile file, RightsView rights) => new MediaDto(
        file.Facts.Id, file.Facts.Name, file.Facts.ContentType, MediaItem.KindOf(file.Facts.ContentType, file.Facts.Name), file.Facts.Size,
        file.Facts.FolderId, file.Facts.UploadedBy, file.Facts.UploadedAt, [], [], 0, null, null, file.CanEdit)
    {
        Rights = MediaRightsDto.From(new MediaRightsValues(RightsLicence.Unknown), rights),
    }.With(file);
}

/// <summary>A page of search results: <see cref="HasMore"/> when the next page may have more.</summary>
public sealed record MediaPage(IReadOnlyList<MediaDto> Items, int Skip, int Take, bool HasMore);

public sealed record MediaChangeDto(int Version, IReadOnlyList<string> Fields, string ChangedBy, DateTimeOffset ChangedAt);

/// <summary>What a bulk change did: the files changed, and the others with why.</summary>
public sealed record BulkResult(IReadOnlyList<Guid> Changed, IReadOnlyList<BulkSkip> Skipped);

public sealed record BulkSkip(Guid FileId, string Reason);

/// <summary>
/// A file whose rights end soon (or ended): the "rights due" list. <see cref="ExpiresAt"/> is the first instant it may
/// no longer be used.
/// </summary>
public sealed record RightsDueDto(Guid FileId, string FileName, MediaKind Kind, RightsLicence Licence, string? Holder,
    DateTimeOffset ExpiresAt, RightsState State, int Version);
