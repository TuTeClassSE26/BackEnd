using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Notifications;

namespace TuteClass.Infrastructure.Persistence.Configurations.Notifications;

public class NotificationOutboxConfiguration : IEntityTypeConfiguration<NotificationOutbox>
{
    public void Configure(EntityTypeBuilder<NotificationOutbox> builder)
    {
        builder.ToTable("NotificationOutbox");

        builder.HasKey(e => e.NotificationOutboxId);

        builder.Property(e => e.EventType).HasMaxLength(80).IsRequired();
        builder.Property(e => e.OperationKey).HasMaxLength(200).IsRequired();
        builder.Property(e => e.EntityVersion).HasMaxLength(100);
        builder.Property(e => e.RecipientUserIdsJson).IsRequired();
        builder.Property(e => e.PayloadJson).IsRequired();
        builder.Property(e => e.Status).HasMaxLength(30).IsRequired();
        builder.Property(e => e.ErrorCode).HasMaxLength(80);

        builder.HasIndex(e => e.EventId)
            .IsUnique()
            .HasDatabaseName("UX_NotificationOutbox_EventId");

        builder.HasIndex(e => e.OperationKey)
            .IsUnique()
            .HasDatabaseName("UX_NotificationOutbox_OperationKey");

        builder.HasIndex(e => new { e.Status, e.NextAttemptAt, e.OccurredAt })
            .HasDatabaseName("IX_NotificationOutbox_Claim");
    }
}
