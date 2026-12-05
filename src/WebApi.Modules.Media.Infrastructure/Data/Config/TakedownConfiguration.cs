using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using soft.square.net.WebApi.Modules.Media.Core.MediaAggregate;
using soft.square.net.WebApi.Modules.Media.Core.TakedownAggregate;

namespace soft.square.net.WebApi.Modules.Media.Infrastructure.Data.Config;

public sealed class FileWithdrawalConfiguration : IEntityTypeConfiguration<FileWithdrawal>
{
    public void Configure(EntityTypeBuilder<FileWithdrawal> withdrawal)
    {
        withdrawal.ToTable("withdrawals");
        withdrawal.Property(w => w.Id).ValueGeneratedNever();
        withdrawal.Property(w => w.Reason).HasConversion<string>().HasMaxLength(20);
        withdrawal.Property(w => w.ChangedAt).IsConcurrencyToken();
        withdrawal.HasIndex(w => new { w.TenantId, w.FileId, w.FileVersion }).IsUnique();
    }
}

public sealed class RightsReminderConfiguration : IEntityTypeConfiguration<RightsReminder>
{
    public void Configure(EntityTypeBuilder<RightsReminder> reminder)
    {
        reminder.ToTable("rights_reminders");
        reminder.Property(r => r.Id).ValueGeneratedNever();
        reminder.Property(r => r.Kind).HasConversion<string>().HasMaxLength(20);
        reminder.Property(r => r.UserId).HasMaxLength(MediaItem.UserIdLength);
        reminder.Property(r => r.FileName).HasMaxLength(MediaItem.FileNameLength);
        reminder.Property(r => r.Sequence).IsConcurrencyToken();
        reminder.HasIndex(r => new { r.TenantId, r.FileId, r.Kind, r.UserId }).IsUnique();
    }
}
