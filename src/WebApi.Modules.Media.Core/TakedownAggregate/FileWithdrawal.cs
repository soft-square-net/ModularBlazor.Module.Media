using System.Text.Json.Serialization;

namespace soft.square.net.WebApi.Modules.Media.Core.TakedownAggregate;

/// <summary>Why a file was withdrawn (Storage's reason classes). <see cref="Legal"/> keeps the bytes under a legal hold.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<WithdrawalReason>))]
public enum WithdrawalReason
{
    Legal,
    Rights,
    Editorial
}

/// <summary>
/// Media's copy of one withdrawal in Storage: a whole file (<see cref="FileVersion"/> 0) or one version, kept current
/// from <c>storage.file-withdrawn.v1</c> / <c>storage.file-reinstated.v1</c>. Storage is the record (who, the note);
/// Media only needs the status for badges, search, the pickers and the publish check. Events may arrive late or twice:
/// one older than <see cref="ChangedAt"/> changes nothing. Kept apart from the media item, so a file nobody described
/// is withdrawn too.
/// </summary>
public sealed class FileWithdrawal : AggregateRoot<Guid>, ITenantOwned
{
    /// <summary><see cref="FileVersion"/> of a withdrawal of the whole file.</summary>
    public const int WholeFile = 0;

    private FileWithdrawal() { } // EF Core

    public string TenantId { get; set; } = "";
    public Guid FileId { get; private set; }
    public int FileVersion { get; private set; }
    public WithdrawalReason Reason { get; private set; }
    public DateTimeOffset WithdrawnAt { get; private set; }
    public DateTimeOffset? ReinstatedAt { get; private set; }
    /// <summary>The time of the newest change applied.</summary>
    public DateTimeOffset ChangedAt { get; private set; }

    public bool Active => ReinstatedAt is null;

    public static FileWithdrawal Of(Guid fileId, int? version, WithdrawalReason reason, DateTimeOffset at)
    {
        if (fileId == Guid.Empty) throw new DomainException("A withdrawal needs its file.");
        if (version is < 1) throw new DomainException("A version number starts at 1.");
        return new FileWithdrawal
        {
            Id = Guid.NewGuid(), FileId = fileId, FileVersion = version ?? WholeFile, Reason = reason, WithdrawnAt = at, ChangedAt = at,
        };
    }

    /// <summary>Withdrawn (again) at <paramref name="at"/>; false when something newer is already applied.</summary>
    public bool Withdraw(WithdrawalReason reason, DateTimeOffset at)
    {
        if (at < ChangedAt) return false;
        var changed = !Active || Reason != reason;
        Reason = reason;
        WithdrawnAt = at;
        ReinstatedAt = null;
        ChangedAt = at;
        return changed;
    }

    /// <summary>Reinstated at <paramref name="at"/>; false when something newer is already applied.</summary>
    public bool Reinstate(DateTimeOffset at)
    {
        if (at < ChangedAt) return false;
        var changed = Active;
        ReinstatedAt = at;
        ChangedAt = at;
        return changed;
    }
}
