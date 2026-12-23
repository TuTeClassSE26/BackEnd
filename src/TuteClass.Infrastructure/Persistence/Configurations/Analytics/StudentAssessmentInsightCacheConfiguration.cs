using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Analytics;

namespace TuteClass.Infrastructure.Persistence.Configurations.Analytics;

public class StudentAssessmentInsightCacheConfiguration : IEntityTypeConfiguration<StudentAssessmentInsightCache>
{
    public void Configure(EntityTypeBuilder<StudentAssessmentInsightCache> builder)
    {
        builder.ToTable("StudentAssessmentInsightCaches");

        builder.HasKey(c => c.InsightCacheId);

        builder.Property(c => c.Timezone).HasMaxLength(64).IsRequired();
        builder.Property(c => c.VisibilityPolicy).HasMaxLength(32).IsRequired();
        builder.Property(c => c.InsightScope).HasMaxLength(32).IsRequired();
        builder.Property(c => c.TargetId).HasMaxLength(256);
        builder.Property(c => c.DataFingerprint).HasMaxLength(64).IsRequired();
        builder.Property(c => c.GenerationConfigVersion).HasMaxLength(64).IsRequired();
        builder.Property(c => c.Status).HasMaxLength(32).IsRequired();
        builder.Property(c => c.OutputJson).HasColumnType("jsonb").IsRequired();
        builder.Property(c => c.GeneratedAt).IsRequired();

        builder.HasIndex(c => new
            {
                c.StudentId,
                c.ClassId,
                c.SubjectId,
                c.FromUtc,
                c.ToUtcExclusive,
                c.Timezone,
                c.VisibilityPolicy,
                c.InsightScope,
                c.TargetId,
                c.DataFingerprint,
                c.GenerationConfigVersion
            })
            .IsUnique()
            .HasDatabaseName("UX_StudentAssessmentInsightCaches_Identity")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasOne(c => c.Student)
            .WithMany()
            .HasForeignKey(c => c.StudentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(c => c.Class)
            .WithMany()
            .HasForeignKey(c => c.ClassId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(c => c.Subject)
            .WithMany()
            .HasForeignKey(c => c.SubjectId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
