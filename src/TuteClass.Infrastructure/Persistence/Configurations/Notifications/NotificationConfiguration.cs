using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Notifications;

namespace TuteClass.Infrastructure.Persistence.Configurations.Notifications;

public class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("Notifications");

        builder.HasKey(n => n.NotificationId);

        builder.Property(n => n.Title).HasMaxLength(255).IsRequired();
        builder.Property(n => n.Summary).HasMaxLength(500).IsRequired();
        builder.Property(n => n.Content).IsRequired();
        builder.Property(n => n.Category).HasMaxLength(30).IsRequired();
        builder.Property(n => n.Type).HasMaxLength(50).IsRequired();
        builder.Property(n => n.RelatedName).HasMaxLength(255);
        builder.Property(n => n.RelatedEntityType).HasMaxLength(50);

        builder.HasIndex(n => new { n.EventId, n.UserId })
            .IsUnique()
            .HasDatabaseName("UX_Notifications_EventId_UserId")
            .HasFilter("\"EventId\" IS NOT NULL");

        builder.HasIndex(n => new { n.UserId, n.CreatedAt, n.NotificationId })
            .IsDescending(false, true, true)
            .HasDatabaseName("IX_Notifications_UserId_CreatedAt_NotificationId")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(n => n.UserId)
            .HasDatabaseName("IX_Notifications_UserId_Unread")
            .HasFilter("\"IsRead\" = false AND \"IsDeleted\" = false");

        builder.HasIndex(n => new { n.UserId, n.IsRead })
            .HasDatabaseName("IX_Notifications_UserId_IsRead")
            .HasFilter("\"IsDeleted\" = false");
    }
}
