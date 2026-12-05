using soft.square.net.WebApi.Modules.Media.Core.MediaAggregate;

namespace soft.square.net.WebApi.Modules.Media.Core.TakedownAggregate;

/// <summary>What a reminder is about.</summary>
public enum ReminderKind
{
    /// <summary>The rights end soon (work item <c>media:rights-expiring</c>).</summary>
    Expiring,
    /// <summary>The rights have ended (work item <c>media:rights-expired</c>).</summary>
    Expired
}

/// <summary>
/// One person's reminder about one file's rights: the record behind a work item (<c>media:rights-expiring:{id}</c> or
/// <c>media:rights-expired:{id}</c>). One row per file, kind and person, reused when the rights get a new end, so a
/// reminder is raised once per end date, even after it was closed.
/// </summary>
public sealed class RightsReminder : AggregateRoot<Guid>, ITenantOwned
{
    private RightsReminder() { } // EF Core

    public string TenantId { get; set; } = "";
    public Guid FileId { get; private set; }
    public ReminderKind Kind { get; private set; }
    public string UserId { get; private set; } = "";
    /// <summary>The end of the rights this reminder was raised for.</summary>
    public DateTimeOffset ExpiresAt { get; private set; }
    public string FileName { get; private set; } = "";
    public bool Open { get; private set; }
    /// <summary>Grows with every change; the work-item events carry it.</summary>
    public long Sequence { get; private set; }
    public DateTimeOffset ChangedAt { get; private set; }

    /// <summary>The work item's id: the file, then the person (one item per person).</summary>
    public string WorkItemId => $"{FileId:D}~{UserId}";

    public static RightsReminder Raise(Guid fileId, ReminderKind kind, string userId, DateTimeOffset expiresAt, string fileName, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(userId)) throw new DomainException("A reminder is for a person.");
        var reminder = new RightsReminder { Id = Guid.NewGuid(), FileId = fileId, Kind = kind, UserId = userId };
        reminder.Reopen(expiresAt, fileName, now);
        return reminder;
    }

    public void Reopen(DateTimeOffset expiresAt, string fileName, DateTimeOffset now)
    {
        ExpiresAt = expiresAt;
        FileName = MediaItem.Trim(fileName, MediaItem.FileNameLength) ?? "";
        Open = true;
        Sequence++;
        ChangedAt = now;
    }

    /// <summary>False when it was closed already.</summary>
    public bool Close(DateTimeOffset now)
    {
        if (!Open) return false;
        Open = false;
        Sequence++;
        ChangedAt = now;
        return true;
    }
}
