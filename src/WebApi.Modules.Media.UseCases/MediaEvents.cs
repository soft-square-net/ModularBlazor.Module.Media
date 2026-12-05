namespace soft.square.net.WebApi.Modules.Media.UseCases;

/// <summary>
/// The integration events Media publishes and handles.
/// <list type="bullet">
/// <item><see cref="ItemDescribed"/>: a file's texts or keywords changed (Module.Search re-indexes it).</item>
/// <item><see cref="RightsChanged"/>: a file's rights changed, with its validity dates (a scheduler re-plans its expiry
/// warnings from it).</item>
/// <item>Storage's <c>storage.item-deleted/restored/purged.v1</c> and <c>storage.file-versioned.v1</c>: keep a media
/// item out of search while its file is in the recycle bin, and its facts current.</item>
/// <item>Storage's <c>storage.file-withdrawn/reinstated.v1</c>: keep the withdrawn status (badge, search, pickers, publish check).</item>
/// </list>
/// </summary>
public static class MediaEvents
{
    public const string ItemDescribed = "media.item-described.v1";
    public const string RightsChanged = "media.rights-changed.v1";

    public const string StorageDeleted = "storage.item-deleted.v1";
    public const string StorageRestored = "storage.item-restored.v1";
    public const string StoragePurged = "storage.item-purged.v1";
    public const string StorageVersioned = "storage.file-versioned.v1";
    public const string StorageWithdrawn = "storage.file-withdrawn.v1";
    public const string StorageReinstated = "storage.file-reinstated.v1";

    /// <summary>The patterns of the events this module handles (the manifest's <c>Subscriptions</c>).</summary>
    public static IReadOnlyList<string> Subscriptions { get; } =
        [StorageDeleted, StorageRestored, StoragePurged, StorageVersioned, StorageWithdrawn, StorageReinstated];

    public static string FileSubject(Guid fileId) => $"file:{fileId:D}";
}

/// <summary>The data of <see cref="MediaEvents.ItemDescribed"/>: the file, the item's new version and what changed.</summary>
public sealed record MediaItemDescribed(Guid FileId, int Version, IReadOnlyList<string> Fields, IReadOnlyList<int> ConceptIds);

/// <summary>Media's copy of Storage's <c>StorageItemChanged</c> (the fields it reads).</summary>
public sealed record StorageItemChanged(string Change, Guid ItemId, string Kind, string Name, Guid? ParentId, int? FileVersion, string By, DateTimeOffset At);

/// <summary>
/// The data of <see cref="MediaEvents.RightsChanged"/>: the file, the item's new version, what changed, and the rights
/// dates now and before (<see cref="ExpiresAt"/> is the first instant the file may no longer be used; null: none).
/// </summary>
public sealed record MediaRightsChanged(
    Guid FileId,
    int Version,
    IReadOnlyList<string> Fields,
    string Licence,
    DateTimeOffset? ValidFrom,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? PreviousExpiresAt);
