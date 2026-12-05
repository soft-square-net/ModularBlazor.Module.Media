namespace soft.square.net.WebApi.Modules.Media.Core.TakedownAggregate;

/// <summary>Every withdrawal (active or reinstated) of these files.</summary>
public sealed class WithdrawalsOfSpec : Specification<FileWithdrawal>
{
    public WithdrawalsOfSpec(IReadOnlyCollection<Guid> fileIds) => Query.Where(w => fileIds.Contains(w.FileId));
}

/// <summary>The active withdrawals: of whole files only, or of whole files and versions.</summary>
public sealed class ActiveWithdrawalsSpec : Specification<FileWithdrawal>
{
    public ActiveWithdrawalsSpec(bool wholeFileOnly)
    {
        Query.Where(w => w.ReinstatedAt == null);
        if (wholeFileOnly) Query.Where(w => w.FileVersion == FileWithdrawal.WholeFile);
    }
}

/// <summary>Every reminder about a file, open or closed.</summary>
public sealed class RemindersOfFileSpec : Specification<RightsReminder>
{
    public RemindersOfFileSpec(Guid fileId) => Query.Where(r => r.FileId == fileId);
}

/// <summary>A person's open reminders about these files.</summary>
public sealed class OpenRemindersOfUserSpec : Specification<RightsReminder>
{
    public OpenRemindersOfUserSpec(IReadOnlyCollection<Guid> fileIds, string userId) =>
        Query.Where(r => r.Open && r.UserId == userId && fileIds.Contains(r.FileId));
}
