using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Schedules;

namespace TuteClass.Infrastructure.Persistence.Configurations.Schedules;

public class SchedulePatternConfiguration : IEntityTypeConfiguration<SchedulePattern>
{
    public void Configure(EntityTypeBuilder<SchedulePattern> builder)
    {
        builder.ToTable("SchedulePatterns");

        builder.HasKey(p => p.PatternId);

        builder.Property(p => p.DaysOfWeek).HasMaxLength(64).IsRequired();
        builder.Property(p => p.StartTime).HasMaxLength(8).IsRequired();
        builder.Property(p => p.EndTime).HasMaxLength(8).IsRequired();
        builder.Property(p => p.RepeatEndType).HasMaxLength(30).IsRequired();

        builder.HasMany(p => p.ClassSessions)
            .WithOne(s => s.Pattern)
            .HasForeignKey(s => s.PatternId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
