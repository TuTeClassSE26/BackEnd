using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Audit;

namespace TuteClass.Infrastructure.Persistence.Configurations.Audit;

public class ActivityLogConfiguration : IEntityTypeConfiguration<ActivityLog>
{
    public void Configure(EntityTypeBuilder<ActivityLog> builder)
    {
        builder.ToTable("ActivityLogs");

        builder.HasKey(l => l.LogId);

        builder.Property(l => l.Action).HasMaxLength(100).IsRequired();
        builder.Property(l => l.EntityName).HasMaxLength(100).IsRequired();
        builder.Property(l => l.Description);

        builder.HasIndex(l => new { l.UserId, l.CreatedAt })
            .HasDatabaseName("IX_ActivityLogs_UserId_CreatedAt");

        builder.HasIndex(l => new { l.EntityName, l.EntityId })
            .HasDatabaseName("IX_ActivityLogs_EntityName_EntityId");
    }
}
