using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Infrastructure.Persistence.Configurations.Assignments;

public class AssignmentAttemptConfiguration : IEntityTypeConfiguration<AssignmentAttempt>
{
    public void Configure(EntityTypeBuilder<AssignmentAttempt> builder)
    {
        builder.ToTable("AssignmentAttempts");
        builder.Ignore(a => a.SessionStatus);
        builder.Property(a => a.ViolationCount).HasDefaultValue(0);
        builder.Property(a => a.SubmitReason).HasMaxLength(30);

        builder.HasKey(a => a.AttemptId);

        builder.Property(a => a.Score).HasPrecision(5, 2);
        builder.Property(a => a.TeacherFeedback);
        builder.Property(a => a.Status).HasMaxLength(30).IsRequired();
        builder.Property(a => a.ConcurrencyToken).IsRequired().IsConcurrencyToken();

        builder.HasIndex(
                a => new { a.AssignmentId, a.StudentId },
                "IX_AssignmentAttempts_AssignmentId_StudentId")
            .HasDatabaseName("IX_AssignmentAttempts_AssignmentId_StudentId")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(
                a => new { a.AssignmentId, a.StudentId },
                "UX_AssignmentAttempts_Active_AssignmentId_StudentId")
            .IsUnique()
            .HasDatabaseName("UX_AssignmentAttempts_Active_AssignmentId_StudentId")
            .HasFilter("\"IsDeleted\" = false AND \"Status\" = 'InProgress'");

        builder.HasIndex(a => a.StudentId)
            .HasDatabaseName("IX_AssignmentAttempts_StudentId")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasMany(a => a.StudentAnswers)
            .WithOne(sa => sa.Attempt)
            .HasForeignKey(sa => sa.AttemptId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
