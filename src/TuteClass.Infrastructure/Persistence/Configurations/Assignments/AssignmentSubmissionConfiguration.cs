using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Infrastructure.Persistence.Configurations.Assignments;

public class AssignmentSubmissionConfiguration : IEntityTypeConfiguration<AssignmentSubmission>
{
    public void Configure(EntityTypeBuilder<AssignmentSubmission> builder)
    {
        builder.ToTable("AssignmentSubmissions");

        builder.HasKey(s => s.SubmissionId);

        builder.Property(s => s.Content);
        builder.Property(s => s.FileUrl).HasMaxLength(500);
        builder.Property(s => s.FileName).HasMaxLength(255);
        builder.Property(s => s.Status).HasMaxLength(30).IsRequired();
        builder.Property(s => s.AIReview);
        builder.Property(s => s.SimilarityScore).HasPrecision(5, 2);
        builder.Property(s => s.TeacherFeedback);

        builder.HasIndex(s => new { s.AssignmentId, s.StudentId })
            .IsUnique()
            .HasDatabaseName("UX_AssignmentSubmissions_AssignmentId_StudentId")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasOne(s => s.Grade)
            .WithOne(g => g.Submission)
            .HasForeignKey<Grade>(g => g.SubmissionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
