using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Curriculum;
using TuteClass.Domain.Enums;

namespace TuteClass.Infrastructure.Persistence.Configurations.Assignments;

public sealed class ExamImportJobConfiguration : IEntityTypeConfiguration<ExamImportJob>
{
    public void Configure(EntityTypeBuilder<ExamImportJob> builder)
    {
        builder.ToTable("ExamImportJobs", table =>
            table.HasCheckConstraint("CK_ExamImportJobs_Progress", "\"Progress\" BETWEEN 0 AND 100"));

        builder.HasKey(j => j.JobId);

        builder.Property(j => j.ExamName).HasMaxLength(255).IsRequired();
        builder.Property(j => j.GradeId).HasMaxLength(50).IsRequired();
        builder.Property(j => j.OriginalFileName).HasMaxLength(255).IsRequired();
        builder.Property(j => j.Source).HasMaxLength(30).IsRequired().HasConversion<string>()
            .HasDefaultValue(ExamImportSource.File);
        builder.Property(j => j.OriginalBucket).HasMaxLength(100);
        builder.Property(j => j.OriginalKey).HasMaxLength(500);
        builder.Property(j => j.PreviewBucket).HasMaxLength(100);
        builder.Property(j => j.PreviewKey).HasMaxLength(500);
        builder.Property(j => j.ResultBucket).HasMaxLength(100);
        builder.Property(j => j.ResultKey).HasMaxLength(500);
        builder.Property(j => j.Status).HasMaxLength(30).IsRequired().HasConversion<string>();
        builder.Property(j => j.CurrentStage).HasMaxLength(100);
        builder.Property(j => j.ErrorCode).HasMaxLength(100);
        builder.Property(j => j.ErrorMessage).HasMaxLength(1000);
        builder.Property(j => j.QuestionPlanJson);
        builder.Property(j => j.TaggingWarning).HasMaxLength(500);
        builder.Property(j => j.ConcurrencyToken).IsRequired().IsConcurrencyToken();

        builder.HasOne<TextbookSeries>()
            .WithMany()
            .HasForeignKey(j => j.TextbookSeriesId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(j => j.Teacher)
            .WithMany()
            .HasForeignKey(j => j.TeacherId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(j => j.Subject)
            .WithMany()
            .HasForeignKey(j => j.SubjectId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(j => j.Session)
            .WithMany()
            .HasForeignKey(j => j.SessionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(j => j.TeacherId)
            .HasDatabaseName("IX_ExamImportJobs_TeacherId")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(j => j.Status)
            .HasDatabaseName("IX_ExamImportJobs_Status")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(j => j.CreatedAt)
            .HasDatabaseName("IX_ExamImportJobs_CreatedAt")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(j => new { j.TeacherId, j.CreatedAt })
            .HasDatabaseName("IX_ExamImportJobs_TeacherId_CreatedAt")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(j => j.AssignmentId)
            .IsUnique()
            .HasDatabaseName("UX_ExamImportJobs_AssignmentId")
            .HasFilter("\"AssignmentId\" IS NOT NULL AND \"IsDeleted\" = false");

        builder.HasOne<TuteClass.Domain.Entities.Assignments.Assignment>()
            .WithOne()
            .HasForeignKey<ExamImportJob>(j => j.AssignmentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
