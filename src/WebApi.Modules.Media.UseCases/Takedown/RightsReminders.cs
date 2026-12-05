using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.WorkItems;
using soft.square.net.WebApi.Modules.Media.Core.TakedownAggregate;

namespace soft.square.net.WebApi.Modules.Media.UseCases.Takedown;

/// <summary>
/// The work items about files' rights (<c>media:rights-expiring</c>, <c>media:rights-expired</c>): one per file and
/// person, <c>Open</c> until the rights change, the file is withdrawn or deleted, or the person dismisses it.
/// Nothing here saves: the caller's save writes the reminders with their events.
/// </summary>
public sealed class RightsReminders(IRepository<RightsReminder> reminders, IIntegrationEvents events, TimeProvider clock)
{
    public const string Module = "media";
    public const string ExpiringType = "rights-expiring";
    public const string ExpiredType = "rights-expired";
    public const string OpenState = "Open";
    public const string DoneState = "Done";

    /// <summary>Closes the file's open reminders that <paramref name="which"/> picks (null: all); answers how many.</summary>
    public async Task<int> CloseAsync(Guid fileId, Func<RightsReminder, bool>? which, CancellationToken ct)
    {
        var closed = 0;
        foreach (var reminder in await reminders.ListAsync(new RemindersOfFileSpec(fileId), ct))
        {
            if (which?.Invoke(reminder) == false || !reminder.Close(clock.GetUtcNow())) continue;
            events.PublishWorkItemStateChanged(Snapshot(reminder), OpenState);
            closed++;
        }
        return closed;
    }

    /// <summary>The event of a reminder that was just raised (or raised again).</summary>
    public void Raised(RightsReminder reminder) => events.PublishWorkItemAssigned(Snapshot(reminder), null);

    public static WorkItemSnapshot Snapshot(RightsReminder reminder)
    {
        var expiring = reminder.Kind == ReminderKind.Expiring;
        var en = $"{(expiring ? "Rights end soon" : "Rights have ended")}: {reminder.FileName}";
        var ar = $"{(expiring ? "تنتهي الحقوق قريبًا" : "انتهت الحقوق")}: {reminder.FileName}";
        return new WorkItemSnapshot(
            new WorkItemRef(Module, expiring ? ExpiringType : ExpiredType, reminder.WorkItemId),
            en, reminder.Open ? OpenState : DoneState, WorkItemAssignee.User(reminder.UserId), reminder.ExpiresAt, null)
        {
            Sequence = reminder.Sequence,
            Titles = new Dictionary<string, string> { ["en"] = en, ["ar"] = ar },
        };
    }
}
