using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.Media.Core.MediaAggregate;
using soft.square.net.WebApi.Modules.Media.Core.TakedownAggregate;
using soft.square.net.WebApi.Modules.Media.UseCases.Media;

namespace soft.square.net.WebApi.Modules.Media.UseCases.Takedown;

/// <summary>
/// The daily expiry job of one tenant:
/// <list type="bullet">
/// <item>rights ending within <c>Media:RightsWarningDays</c>: a <c>rights-expiring</c> work item for whoever recorded
/// the rights (the <c>media.takedown</c> holders when nobody is known);</item>
/// <item>rights that ended: a <c>rights-expired</c> work item for the <c>media.takedown</c> holders (whoever recorded
/// the rights when nobody holds it), and the warning is closed;</item>
/// <item>with <c>Media:AutoWithdrawOnExpiry</c> (off unless set), the whole file is withdrawn in Storage (reason
/// <c>rights</c>), once per end date: a person's reinstatement stays.</item>
/// </list>
/// A reminder is raised once per end date, so running it again changes nothing.
/// </summary>
public sealed class RightsSweep(
    IRepository<MediaItem> items, IRepository<RightsReminder> reminders, IReadRepository<FileWithdrawal> withdrawals,
    RightsReminders work, IGrantStore grants, IStorageWithdrawals storage, IMediaHistory history, TimeProvider clock,
    IOptions<MediaOptions> options, ILogger<RightsSweep> log)
{
    public const int Batch = 200;
    /// <summary>Who the history names for an automatic withdrawal.</summary>
    public const string By = "media-expiry";

    public async Task RunAsync(string tenantId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var warning = TimeSpan.FromDays(Math.Clamp(options.Value.RightsWarningDays, 0, 3650));
        var autoWithdraw = options.Value.AutoWithdrawsOnExpiry(tenantId);
        var holders = (await grants.ListHoldersAsync(MediaPermissions.Takedown, [AccessScope.Tenant], ct))
            .Where(g => g.IsActiveAt(now)).Select(g => g.UserId).Distinct().ToList();

        for (var skip = 0; !ct.IsCancellationRequested; skip += Batch)
        {
            var due = await items.ListAsync(new RightsDueSpec(now + warning, null, skip, Batch), ct);
            foreach (var item in due)
            {
                try
                {
                    await CheckAsync(item, now, holders, autoWithdraw, ct);
                }
                catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    log.LogWarning(e, "Media's expiry job could not handle file {File}; it tries again at the next run.", item.Id);
                }
            }
            if (due.Count < Batch) return;
        }
    }

    private async Task CheckAsync(MediaItem item, DateTimeOffset now, IReadOnlyList<string> holders, bool autoWithdraw, CancellationToken ct)
    {
        if (item.RightsExpireAt is not { } end) return;
        var expired = end <= now;
        var withdrawn = (await withdrawals.ListAsync(new WithdrawalsOfSpec([item.Id]), ct))
            .Any(w => w.Active && w.FileVersion == FileWithdrawal.WholeFile);
        // A person already took the file down: nothing left to remind anyone of.
        if (withdrawn && item.AutoWithdrawnFor != end) return;

        var recorder = item.RightsBy ?? item.UpdatedBy;
        IReadOnlyList<string> people = expired
            ? (holders.Count > 0 ? holders : [recorder])
            : item.RightsBy is { Length: > 0 } by ? [by] : holders.Count > 0 ? holders : [recorder];
        if (expired) await work.CloseAsync(item.Id, r => r.Kind == ReminderKind.Expiring, ct);
        await RaiseAsync(item, expired ? ReminderKind.Expired : ReminderKind.Expiring, end, people, now, ct);

        if (!expired || !autoWithdraw || withdrawn || item.AutoWithdrawnFor == end) return;
        var call = await storage.WithdrawAsync(item.Id, null, WithdrawalReason.Rights,
            $"The rights ended on {end.UtcDateTime:yyyy-MM-dd HH:mm} UTC (withdrawn automatically).", ct);
        if (call.Status != StorageCallStatus.Done)
        {
            log.LogWarning("Media could not withdraw expired file {File}: Storage answered {Status} {Detail}. Check Media's service client.",
                item.Id, call.Status, call.Detail);
            return;
        }
        item.MarkAutoWithdrawn();
        history.Add(new MediaChange(item.Id, item.Version, ["withdrawn", "reason:rights"], By, now));
        await items.UpdateAsync(item, ct);
    }

    private async Task RaiseAsync(MediaItem item, ReminderKind kind, DateTimeOffset end, IReadOnlyList<string> people, DateTimeOffset now,
        CancellationToken ct)
    {
        var known = (await reminders.ListAsync(new RemindersOfFileSpec(item.Id), ct)).Where(r => r.Kind == kind).ToList();
        var added = new List<RightsReminder>();
        foreach (var user in people.Where(p => !string.IsNullOrWhiteSpace(p)).Distinct())
        {
            var reminder = known.FirstOrDefault(r => r.UserId == user);
            if (reminder is null)
            {
                reminder = RightsReminder.Raise(item.Id, kind, user, end, item.FileName, now);
                added.Add(reminder);
            }
            else if (reminder.ExpiresAt == end) continue; // raised for this end already, open or not
            else reminder.Reopen(end, item.FileName, now);
            work.Raised(reminder);
        }
        // Either way one save writes the reminders, a warning just closed and their events (nothing to do saves nothing).
        if (added.Count > 0) await reminders.AddRangeAsync(added, ct);
        else await reminders.SaveChangesAsync(ct);
    }
}
