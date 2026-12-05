using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.Media.Core.MediaAggregate;
using soft.square.net.WebApi.Modules.Media.Core.TakedownAggregate;
using soft.square.net.WebApi.Modules.Media.UseCases.Media;

namespace soft.square.net.WebApi.Modules.Media.UseCases.Takedown;

public static class TakedownRules
{
    public const string NoRight = "You may not withdraw files (media.takedown).";
    public const int NoteLength = 1000;
    public const string ContentOwner = "content";
    public const string PostPrefix = "post:";
    /// <summary>The most posts whose titles are read for one answer.</summary>
    public const int MaxPostTitles = 30;
}

/// <summary>What "Withdraw…" shows about a file (<c>media.takedown</c>).</summary>
public sealed record TakedownInfoQuery(Guid FileId) : IQuery<Result<TakedownInfoDto>>;

public sealed class TakedownInfoHandler(
    IReadRepository<MediaItem> items, IStorageFiles storage, IStorageWithdrawals takedown, IPostSource posts, IAccessScopes access,
    TimeProvider clock, IOptions<MediaOptions> options) : IQueryHandler<TakedownInfoQuery, Result<TakedownInfoDto>>
{
    public async ValueTask<Result<TakedownInfoDto>> Handle(TakedownInfoQuery query, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 }) return Result<TakedownInfoDto>.Unauthorized("Sign in first.");
        var view = await RightsView.ForAsync(access, clock, options.Value, ct);
        if (!view.CanTakedown) return Result<TakedownInfoDto>.Forbidden(TakedownRules.NoRight);
        var file = (await storage.GetAsync([query.FileId], ct)).FirstOrDefault(f => f.IsFile && f.Facts.Id == query.FileId);
        if (file is null || !file.CanRead) return Result<TakedownInfoDto>.NotFound(MediaRules.NotFound(query.FileId));

        var item = (await items.ListAsync(new MediaByIdsSpec([query.FileId]), ct)).FirstOrDefault();
        var rights = MediaRightsDto.From(item?.Rights ?? new MediaRightsValues(RightsLicence.Unknown), view);
        var versions = (await takedown.VersionsAsync(query.FileId, ct))?.Select(v => v.Number).OrderDescending().ToList() ?? [];
        if (versions.Count == 0 && file.FileVersion > 0) versions = [file.FileVersion];
        var withdrawals = (await takedown.ListAsync(query.FileId, ct) ?? [])
            .OrderByDescending(w => w.At)
            .Select(w => new WithdrawalDto(w.Version, w.Reason, w.Note, w.By, w.At, w.ReinstatedAt)).ToList();

        var holds = await takedown.HoldsAsync(query.FileId, ct);
        var used = (holds ?? [])
            .Where(h => h.Owner == TakedownRules.ContentOwner && h.Reference.StartsWith(TakedownRules.PostPrefix, StringComparison.Ordinal))
            .GroupBy(h => h.Reference[TakedownRules.PostPrefix.Length..])
            .Select(g => (Id: g.Key, g.First().FileVersion))
            .ToList();
        var listed = new List<TakedownPostDto>(used.Count);
        foreach (var (id, version) in used)
        {
            var post = listed.Count < TakedownRules.MaxPostTitles ? await posts.GetAsync(id, ct) : null;
            listed.Add(new TakedownPostDto(id, post?.Title, post?.State, version));
        }
        return new TakedownInfoDto(query.FileId, file.Facts.Name, file.FileVersion, versions, rights, listed, holds is not null, withdrawals);
    }
}

/// <summary>
/// Withdraw a file from public use (<c>media.takedown</c>; Storage also asks the caller for <c>storage.withdraw</c>):
/// the whole file (<paramref name="Version"/> null, the default) or one version. Storage does the withdrawing; Media
/// records its status at once (the events keep it current), leaves a history row and closes the file's rights
/// reminders when the whole file went.
/// </summary>
public sealed record WithdrawMediaCommand(Guid FileId, int? Version, WithdrawalReason Reason, string? Note) : ICommand<Result<MediaDto>>;

public sealed class WithdrawMediaHandler(
    IRepository<MediaItem> items, IRepository<FileWithdrawal> withdrawals, IStorageFiles storage, IStorageWithdrawals takedown,
    RightsReminders reminders, IMediaHistory history, IAccessScopes access, TimeProvider clock, IOptions<MediaOptions> options,
    ILogger<WithdrawMediaHandler> log) : ICommandHandler<WithdrawMediaCommand, Result<MediaDto>>
{
    public async ValueTask<Result<MediaDto>> Handle(WithdrawMediaCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<MediaDto>.Unauthorized("Sign in first.");
        var view = await RightsView.ForAsync(access, clock, options.Value, ct);
        if (!view.CanTakedown) return Result<MediaDto>.Forbidden(TakedownRules.NoRight);
        if (!Enum.IsDefined(command.Reason)) return Result<MediaDto>.Invalid(new ValidationError("reason", "Choose legal, rights or editorial."));
        if (command.Version is < 1) return Result<MediaDto>.Invalid(new ValidationError("version", "A version number starts at 1."));
        var note = string.IsNullOrWhiteSpace(command.Note) ? null : command.Note.Trim();
        if (note?.Length > TakedownRules.NoteLength)
            return Result<MediaDto>.Invalid(new ValidationError("note", $"A note is at most {TakedownRules.NoteLength} characters."));

        var file = (await storage.GetAsync([command.FileId], ct)).FirstOrDefault(f => f.IsFile && f.Facts.Id == command.FileId);
        if (file is null || !file.CanRead) return Result<MediaDto>.NotFound(MediaRules.NotFound(command.FileId));

        var call = await takedown.WithdrawAsync(command.FileId, command.Version, command.Reason, note, ct);
        switch (call.Status)
        {
            case StorageCallStatus.Forbidden:
                return Result<MediaDto>.Forbidden(call.Detail ?? "Storage refused: you also need storage.withdraw.");
            case StorageCallStatus.NotFound:
                return Result<MediaDto>.NotFound(call.Detail ?? MediaRules.NotFound(command.FileId));
            case StorageCallStatus.Conflict:
                return Result<MediaDto>.Conflict(call.Detail ?? "Storage refused: the file changed meanwhile.");
            case StorageCallStatus.Invalid:
                return Result<MediaDto>.Invalid(new ValidationError("version", call.Detail ?? "Storage refused the withdrawal."));
        }

        // The file is withdrawn. From here on Media only records it.
        var now = view.Now;
        var item = (await items.ListAsync(new MediaByIdsSpec([command.FileId]), ct)).FirstOrDefault();
        var isNew = item is null;
        item ??= MediaItem.Create(file.Facts, me, now); // so an undescribed file shows under "Withdrawn"
        item.SyncFile(file.Facts);
        history.Add(new MediaChange(item.Id, item.Version,
            [command.Version is { } v ? $"withdrawn-version:{v}" : "withdrawn", $"reason:{command.Reason.ToString().ToLowerInvariant()}"], me, now));
        if (command.Version is null) await reminders.CloseAsync(command.FileId, null, ct);
        if (isNew) await items.AddAsync(item, ct);
        else await items.UpdateAsync(item, ct);

        var known = (await withdrawals.ListAsync(new WithdrawalsOfSpec([command.FileId]), ct)).ToList();
        var row = known.FirstOrDefault(w => w.FileVersion == (command.Version ?? FileWithdrawal.WholeFile));
        var at = call.At ?? now; // Storage's own time, so its event is never taken for an older one
        try
        {
            if (row is null)
            {
                row = FileWithdrawal.Of(command.FileId, command.Version, command.Reason, at);
                known.Add(row);
                await withdrawals.AddAsync(row, ct);
            }
            else
            {
                row.Withdraw(command.Reason, at);
                await withdrawals.SaveChangesAsync(ct);
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Storage's event got there first (the same row): the event brings the status.
            log.LogInformation(e, "Media did not record the withdrawal of {File} itself; Storage's event will.", command.FileId);
        }
        return MediaDto.From(item, file.CanEdit, view).With(file) with
        {
            Takedown = MediaTakedownDto.From([.. known.Where(w => w.Active)], file.FileVersion, true, false),
        };
    }
}

/// <summary>Close the caller's own rights reminders about a file ("seen, nothing more to do").</summary>
public sealed record DismissRemindersCommand(Guid FileId) : ICommand<Result<int>>;

public sealed class DismissRemindersHandler(IRepository<RightsReminder> store, RightsReminders reminders, IAccessScopes access)
    : ICommandHandler<DismissRemindersCommand, Result<int>>
{
    public async ValueTask<Result<int>> Handle(DismissRemindersCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<int>.Unauthorized("Sign in first.");
        var closed = await reminders.CloseAsync(command.FileId, r => r.UserId == me, ct);
        if (closed > 0) await store.SaveChangesAsync(ct);
        return closed;
    }
}
