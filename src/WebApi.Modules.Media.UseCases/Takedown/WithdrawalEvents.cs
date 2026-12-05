using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Modules.Media.Core.MediaAggregate;
using soft.square.net.WebApi.Modules.Media.Core.TakedownAggregate;

namespace soft.square.net.WebApi.Modules.Media.UseCases.Takedown;

/// <summary>The data of <c>storage.file-withdrawn.v1</c> and <c>storage.file-reinstated.v1</c> (the fields Media reads).</summary>
public sealed record StorageFileWithdrawal(string? TenantId, Guid ItemId, int? Version, string? Reason, DateTimeOffset At);

/// <summary>
/// Keeps Media's copy of the withdrawals current from Storage's events, wherever the withdrawal was made. As in Storage,
/// a reinstatement ends the withdrawal it names: without a version the whole file's, not a version's own. A whole-file
/// withdrawal closes the file's rights reminders, except the "expired" one while the tenant withdraws expired files by
/// itself (someone should still hear of it).
/// <para>A new version (<c>storage.file-versioned.v1</c>) starts clean after an editorial whole-file withdrawal, as in
/// Storage, so Media ends its copy of that withdrawal; legal and rights withdrawals cover every later version too.</para>
/// </summary>
public sealed class WithdrawalEventsHandler(
    IRepository<FileWithdrawal> withdrawals, IReadRepository<MediaItem> items, RightsReminders reminders, TimeProvider clock,
    IOptions<MediaOptions> options) : IIntegrationEventHandler
{
    public async Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        if (envelope.Type == MediaEvents.StorageVersioned)
        {
            await NewVersionAsync(envelope, ct);
            return;
        }
        if (envelope.Type is not (MediaEvents.StorageWithdrawn or MediaEvents.StorageReinstated)) return;
        var data = envelope.DataAs<StorageFileWithdrawal>();
        if (data is null || data.ItemId == Guid.Empty || data.Version is < 1) return;
        var number = data.Version ?? FileWithdrawal.WholeFile;
        var row = (await withdrawals.ListAsync(new WithdrawalsOfSpec([data.ItemId]), ct)).FirstOrDefault(w => w.FileVersion == number);

        if (envelope.Type == MediaEvents.StorageWithdrawn)
        {
            // A reason this Media does not know is treated as the strictest.
            var reason = Enum.TryParse<WithdrawalReason>(data.Reason, ignoreCase: true, out var parsed) ? parsed : WithdrawalReason.Legal;
            if (data.Version is null && (row is null || data.At >= row.ChangedAt)) await CloseRemindersAsync(data, ct);
            if (row is null) await withdrawals.AddAsync(FileWithdrawal.Of(data.ItemId, data.Version, reason, data.At), ct);
            else row.Withdraw(reason, data.At);
            return;
        }

        if (row is not null)
        {
            row.Reinstate(data.At);
            return;
        }
        // Remembered even when nothing was known, so an older "withdrawn" arriving later changes nothing.
        var late = FileWithdrawal.Of(data.ItemId, data.Version, WithdrawalReason.Editorial, data.At);
        late.Reinstate(data.At);
        await withdrawals.AddAsync(late, ct);
    }

    private async Task NewVersionAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        var data = envelope.DataAs<StorageItemChanged>();
        if (data is null || data.ItemId == Guid.Empty) return;
        var whole = (await withdrawals.ListAsync(new WithdrawalsOfSpec([data.ItemId]), ct))
            .FirstOrDefault(w => w.Active && w.FileVersion == FileWithdrawal.WholeFile && w.Reason == WithdrawalReason.Editorial);
        whole?.Reinstate(data.At); // ignored when the upload is older than the withdrawal
    }

    private async Task CloseRemindersAsync(StorageFileWithdrawal data, CancellationToken ct)
    {
        var item = (await items.ListAsync(new MediaByIdsSpec([data.ItemId]), ct)).FirstOrDefault();
        var keepExpired = options.Value.AutoWithdrawsOnExpiry(data.TenantId)
                          && item?.RightsExpireAt is { } end && end <= clock.GetUtcNow();
        await reminders.CloseAsync(data.ItemId, r => !(keepExpired && r.Kind == ReminderKind.Expired), ct);
    }
}
