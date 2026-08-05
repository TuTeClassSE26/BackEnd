using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Communication;

namespace TuteClass.Infrastructure.Persistence.Configurations.Communication;

public class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("Notifications");

        builder.HasKey(n => n.NotificationId);

        builder.Property(n => n.Title).HasMaxLength(255).IsRequired();
        builder.Property(n => n.Content).IsRequired();
        builder.Property(n => n.Type).HasMaxLength(50).IsRequired();

        builder.HasIndex(n => new { n.UserId, n.IsRead })
            .HasDatabaseName("IX_Notifications_UserId_IsRead")
            .HasFilter("\"IsDeleted\" = false");
    }
}
