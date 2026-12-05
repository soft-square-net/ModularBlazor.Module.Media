using soft.square.net.WebApi.Modules.Media.Core.TakedownAggregate;
using soft.square.net.WebApi.Modules.Media.UseCases.Media;

namespace soft.square.net.WebApi.Modules.Media.UseCases.Takedown;

/// <summary>
/// Whether a file is withdrawn. <see cref="Withdrawn"/>: the whole file. <see cref="CurrentVersionWithdrawn"/>: what
/// would be picked or published now is withdrawn (the whole file, or its current version): pickers hide it.
/// <see cref="Versions"/>: versions withdrawn on their own. <see cref="Reason"/> and <see cref="At"/>: of the whole
/// file's withdrawal, else of the newest version's (<c>Legal</c>, <c>Rights</c>, <c>Editorial</c>). <see cref="CanTakedown"/>: the caller holds <c>media.takedown</c>.
/// <see cref="HasReminder"/>: the caller has an open rights reminder about the file.
/// </summary>
public sealed record MediaTakedownDto(
    bool Withdrawn,
    bool CurrentVersionWithdrawn,
    string? Reason,
    DateTimeOffset? At,
    IReadOnlyList<int> Versions,
    bool CanTakedown,
    bool HasReminder)
{
    public static MediaTakedownDto None { get; } = new(false, false, null, null, [], false, false);

    public static MediaTakedownDto From(IReadOnlyList<FileWithdrawal> active, int currentVersion, bool canTakedown, bool hasReminder)
    {
        var whole = active.FirstOrDefault(w => w.FileVersion == FileWithdrawal.WholeFile);
        var shown = whole ?? active.OrderByDescending(w => w.WithdrawnAt).FirstOrDefault();
        var versions = active.Where(w => w.FileVersion != FileWithdrawal.WholeFile).Select(w => w.FileVersion).Order().ToList();
        return new(whole is not null, whole is not null || versions.Contains(currentVersion), shown?.Reason.ToString(), shown?.WithdrawnAt,
            versions, canTakedown, hasReminder);
    }
}

/// <summary>A published post that uses the file (Storage's hold with owner <c>content</c>). Title and state: when the caller may read it.</summary>
public sealed record TakedownPostDto(string PostId, string? Title, string? State, int? FileVersion);

public sealed record WithdrawalDto(int? Version, WithdrawalReason Reason, string? Note, string? By, DateTimeOffset At, DateTimeOffset? ReinstatedAt);

/// <summary>
/// What someone withdrawing a file sees first: the file, its versions, its rights, the published posts that use it and
/// the withdrawals Storage already has. <see cref="PostsKnown"/> false: Storage did not say which posts use it.
/// </summary>
public sealed record TakedownInfoDto(
    Guid FileId,
    string FileName,
    int FileVersion,
    IReadOnlyList<int> Versions,
    MediaRightsDto Rights,
    IReadOnlyList<TakedownPostDto> Posts,
    bool PostsKnown,
    IReadOnlyList<WithdrawalDto> Withdrawals);

/// <summary>Reads the takedown status shown with files.</summary>
public sealed class TakedownStates(IReadRepository<FileWithdrawal> withdrawals, IReadRepository<RightsReminder> reminders, IAccessScopes access)
{
    /// <summary>The files with <see cref="MediaDto.Takedown"/> filled.</summary>
    public async Task<IReadOnlyList<MediaDto>> ApplyAsync(IReadOnlyList<MediaDto> files, RightsView view, CancellationToken ct)
    {
        if (files.Count == 0) return files;
        var ids = files.Select(f => f.FileId).ToList();
        var active = (await withdrawals.ListAsync(new WithdrawalsOfSpec(ids), ct)).Where(w => w.Active).ToLookup(w => w.FileId);
        var mine = access.UserId is { Length: > 0 } me
            ? (await reminders.ListAsync(new OpenRemindersOfUserSpec(ids, me), ct)).Select(r => r.FileId).ToHashSet()
            : [];
        return [.. files.Select(f => f with
        {
            Takedown = MediaTakedownDto.From([.. active[f.FileId]], f.FileVersion, view.CanTakedown, mine.Contains(f.FileId)),
        })];
    }

    /// <summary>The files with an active withdrawal (of the whole file only, or of any version too).</summary>
    public async Task<IReadOnlyList<Guid>> WithdrawnIdsAsync(bool wholeFileOnly, CancellationToken ct) =>
        [.. (await withdrawals.ListAsync(new ActiveWithdrawalsSpec(wholeFileOnly), ct)).Select(w => w.FileId).Distinct()];
}
