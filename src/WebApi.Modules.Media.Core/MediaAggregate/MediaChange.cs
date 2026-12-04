namespace soft.square.net.WebApi.Modules.Media.Core.MediaAggregate;

/// <summary>
/// One change to a media item, for its history (who, when, which fields): "description:ar", "alt:en",
/// "keyword-added:12", "keyword-removed:7". Written in the same save as the change; never edited.
/// </summary>
public sealed class MediaChange : EntityBase<long>, IAggregateRoot, ITenantOwned
{
    public const int FieldsLength = 2000;

    private MediaChange() { } // EF Core

    public MediaChange(Guid fileId, int version, IEnumerable<string> fields, string by, DateTimeOffset at)
    {
        FileId = fileId;
        Version = version;
        var joined = string.Join(' ', fields);
        Fields = joined.Length <= FieldsLength ? joined : joined[..FieldsLength];
        ChangedBy = by;
        ChangedAt = at;
    }

    public string TenantId { get; set; } = "";
    public Guid FileId { get; private set; }
    /// <summary>The item's version after the change.</summary>
    public int Version { get; private set; }
    /// <summary>The changed fields, space separated.</summary>
    public string Fields { get; private set; } = "";
    public string ChangedBy { get; private set; } = "";
    public DateTimeOffset ChangedAt { get; private set; }
}
