using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Analytics;

namespace TuteClass.Infrastructure.Persistence.Configurations.Analytics;

public class StudentTopicPerformanceConfiguration : IEntityTypeConfiguration<StudentTopicPerformance>
{
    public void Configure(EntityTypeBuilder<StudentTopicPerformance> builder)
    {
        builder.ToTable("StudentTopicPerformances");

        builder.HasKey(p => p.PerformanceId);

        builder.Property(p => p.AvgScore).HasPrecision(5, 2);
        builder.Property(p => p.WeaknessLevel).HasMaxLength(50).IsRequired();
        builder.Property(p => p.MasteryLevel).HasMaxLength(50).IsRequired();

        builder.HasIndex(p => new { p.StudentId, p.TopicId })
            .IsUnique()
            .HasDatabaseName("UX_StudentTopicPerformance_StudentId_TopicId")
            .HasFilter("\"IsDeleted\" = false");
    }
}
