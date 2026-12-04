using soft.square.net.WebApi.Modules.Media.Core.MediaAggregate;

namespace soft.square.net.WebApi.Modules.Media.UseCases.Media;

public sealed record MediaTextDto(string Language, string? Description, string? AltText, string? Caption, string? Credit);

public sealed record MediaKeywordDto(int ConceptId, string? NameAr, string? NameEn);

/// <summary>
/// A file and what Media knows about it. <see cref="Version"/> 0: not described yet (no texts, no keywords).
/// <see cref="CanEdit"/>: the caller holds Write extended attributes on the file. From Storage, at the time of the
/// request: <see cref="FileVersion"/>, <see cref="Scan"/> (a file that is not "Clean" cannot be opened or picked),
/// <see cref="PublicPath"/> (relative to the gateway, in a public folder only) and <see cref="ThumbnailUrl"/>
/// (short-lived).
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

    /// <summary>With what Storage says about the file now.</summary>
    public MediaDto With(StorageFile file) => this with
    {
        FileVersion = file.FileVersion, Scan = file.Scan, PublicPath = file.PublicPath, ThumbnailUrl = file.ThumbnailUrl,
    };

    public static MediaDto From(MediaItem item, bool canEdit) => new(
        item.Id, item.FileName, item.ContentType, item.Kind, item.Size, item.FolderId, item.UploadedBy, item.UploadedAt,
        [.. MediaItem.Languages.Select(item.TextIn).OfType<MediaText>().Select(t => new MediaTextDto(t.Language, t.Description, t.AltText, t.Caption, t.Credit))],
        [.. item.Keywords.Select(k => new MediaKeywordDto(k.ConceptId, k.NameAr, k.NameEn))],
        item.Version, item.UpdatedAt, item.UpdatedBy, canEdit);

    /// <summary>A file nobody described yet.</summary>
    public static MediaDto Blank(StorageFile file) => new MediaDto(
        file.Facts.Id, file.Facts.Name, file.Facts.ContentType, MediaItem.KindOf(file.Facts.ContentType, file.Facts.Name), file.Facts.Size,
        file.Facts.FolderId, file.Facts.UploadedBy, file.Facts.UploadedAt, [], [], 0, null, null, file.CanEdit).With(file);
}

/// <summary>A page of search results: <see cref="HasMore"/> when the next page may have more.</summary>
public sealed record MediaPage(IReadOnlyList<MediaDto> Items, int Skip, int Take, bool HasMore);

public sealed record MediaChangeDto(int Version, IReadOnlyList<string> Fields, string ChangedBy, DateTimeOffset ChangedAt);

/// <summary>What a bulk change did: the files changed, and the others with why.</summary>
public sealed record BulkResult(IReadOnlyList<Guid> Changed, IReadOnlyList<BulkSkip> Skipped);

public sealed record BulkSkip(Guid FileId, string Reason);
