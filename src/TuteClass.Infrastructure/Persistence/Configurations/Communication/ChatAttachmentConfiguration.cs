using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Communication;

namespace TuteClass.Infrastructure.Persistence.Configurations.Communication;

public class ChatAttachmentConfiguration : IEntityTypeConfiguration<ChatAttachment>
{
    public void Configure(EntityTypeBuilder<ChatAttachment> builder)
    {
        builder.ToTable("ChatAttachments");

        builder.HasKey(e => e.AttachmentId);

        builder.Property(e => e.BucketName).HasMaxLength(120).IsRequired();
        builder.Property(e => e.StorageRegion).HasMaxLength(40).IsRequired();
        builder.Property(e => e.ObjectKey).HasMaxLength(400).IsRequired();
        builder.Property(e => e.Sha256).HasMaxLength(64).IsRequired();
        builder.Property(e => e.S3VersionId).HasMaxLength(200);
        builder.Property(e => e.OriginalFileName).HasMaxLength(255).IsRequired();
        builder.Property(e => e.MediaKind).HasMaxLength(20).IsRequired();
        builder.Property(e => e.ContentType).HasMaxLength(120).IsRequired();
        builder.Property(e => e.Status).HasMaxLength(20).IsRequired();
        builder.Property(e => e.SizeBytes).IsRequired();

        builder.HasIndex(e => new { e.MessageId, e.AttachmentId })
            .IsUnique()
            .HasDatabaseName("UX_ChatAttachments_MessageId_AttachmentId")
            .HasFilter("\"MessageId\" IS NOT NULL AND \"IsDeleted\" = false");

        builder.HasIndex(e => new { e.Status, e.ExpiresAt })
            .HasDatabaseName("IX_ChatAttachments_Status_ExpiresAt");

        builder.HasIndex(e => new { e.ConversationId, e.UploadedByUserId, e.Status })
            .HasDatabaseName("IX_ChatAttachments_Conversation_Uploader_Status");

        builder.HasOne(e => e.Conversation)
            .WithMany(c => c.Attachments)
            .HasForeignKey(e => e.ConversationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Message)
            .WithMany(m => m.Attachments)
            .HasForeignKey(e => e.MessageId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.UploadedBy)
            .WithMany()
            .HasForeignKey(e => e.UploadedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
