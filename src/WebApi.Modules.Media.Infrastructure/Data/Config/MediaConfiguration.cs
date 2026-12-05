using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using soft.square.net.WebApi.Modules.Media.Core.MediaAggregate;

namespace soft.square.net.WebApi.Modules.Media.Infrastructure.Data.Config;

public sealed class MediaItemConfiguration : IEntityTypeConfiguration<MediaItem>
{
    public void Configure(EntityTypeBuilder<MediaItem> item)
    {
        item.ToTable("items");
        item.Property(m => m.Id).ValueGeneratedNever(); // the Storage file id
        item.Property(m => m.FileName).HasMaxLength(MediaItem.FileNameLength);
        item.Property(m => m.ContentType).HasMaxLength(MediaItem.ContentTypeLength);
        item.Property(m => m.Kind).HasConversion<string>().HasMaxLength(20);
        item.Property(m => m.UploadedBy).HasMaxLength(MediaItem.UserIdLength);
        item.Property(m => m.CreatedBy).HasMaxLength(MediaItem.UserIdLength);
        item.Property(m => m.UpdatedBy).HasMaxLength(MediaItem.UserIdLength);
        // Bounded, so every engine stores them as ordinary string columns (Oracle: NVARCHAR2(2000), never NCLOB, so search can use them).
        item.Property(m => m.SearchKey).HasMaxLength(MediaItem.SearchKeyLength);
        item.Property(m => m.DetailsAr).HasMaxLength(MediaItem.DetailsLength);
        item.Property(m => m.DetailsEn).HasMaxLength(MediaItem.DetailsLength);
        item.Property(m => m.Version).IsConcurrencyToken();
        // Rights: every existing item starts "Unknown" (the column default) with no dates.
        item.Property(m => m.Licence).HasConversion<string>().HasMaxLength(20).HasDefaultValue(RightsLicence.Unknown);
        item.Property(m => m.LicenceNote).HasMaxLength(MediaRights.LicenceNoteLength);
        item.Property(m => m.RightsHolder).HasMaxLength(MediaRights.HolderLength);
        item.Property(m => m.RightsSource).HasMaxLength(MediaRights.SourceLength);
        item.Property(m => m.UsageRestrictions).HasMaxLength(MediaRights.RestrictionsLength);
        item.Property(m => m.RightsBy).HasMaxLength(MediaItem.UserIdLength);
        item.HasIndex(m => new { m.TenantId, m.RightsExpireAt });
        item.HasIndex(m => new { m.TenantId, m.Licence });
        item.HasIndex(m => new { m.TenantId, m.UploadedAt });
        item.HasIndex(m => new { m.TenantId, m.FolderId });

        item.OwnsMany(m => m.Texts, text =>
        {
            text.ToTable("item_texts");
            text.WithOwner().HasForeignKey("ItemId");
            text.HasKey(t => t.Id);
            text.Property(t => t.Language).HasMaxLength(10);
            text.Property(t => t.Description).HasMaxLength(MediaText.DescriptionLength);
            text.Property(t => t.AltText).HasMaxLength(MediaText.AltTextLength);
            text.Property(t => t.Caption).HasMaxLength(MediaText.CaptionLength);
            text.Property(t => t.Credit).HasMaxLength(MediaText.CreditLength);
            text.HasIndex("ItemId", nameof(MediaText.Language)).IsUnique();
        });
        item.Navigation(m => m.Texts).UsePropertyAccessMode(PropertyAccessMode.Field);

        item.OwnsMany(m => m.Keywords, keyword =>
        {
            keyword.ToTable("item_keywords");
            keyword.WithOwner().HasForeignKey("ItemId");
            keyword.HasKey(k => k.Id);
            keyword.Property(k => k.NameAr).HasMaxLength(MediaKeyword.NameLength);
            keyword.Property(k => k.NameEn).HasMaxLength(MediaKeyword.NameLength);
            keyword.HasIndex(k => k.ConceptId);
            keyword.HasIndex("ItemId", nameof(MediaKeyword.ConceptId)).IsUnique();
        });
        item.Navigation(m => m.Keywords).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class MediaChangeConfiguration : IEntityTypeConfiguration<MediaChange>
{
    public void Configure(EntityTypeBuilder<MediaChange> change)
    {
        change.ToTable("item_changes");
        change.Property(c => c.Fields).HasMaxLength(MediaChange.FieldsLength);
        change.Property(c => c.ChangedBy).HasMaxLength(MediaItem.UserIdLength);
        change.HasIndex(c => new { c.TenantId, c.FileId, c.ChangedAt });
    }
}
