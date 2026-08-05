using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Infrastructure.Persistence.Configurations.Assignments;

public class AssignmentAttemptConfiguration : IEntityTypeConfiguration<AssignmentAttempt>
{
    public void Configure(EntityTypeBuilder<AssignmentAttempt> builder)
    {
        builder.ToTable("AssignmentAttempts");

        builder.HasKey(a => a.AttemptId);

        builder.Property(a => a.Score).HasPrecision(5, 2);
        builder.Property(a => a.Status).HasMaxLength(30).IsRequired();

        builder.HasIndex(a => new { a.AssignmentId, a.StudentId })
            .HasDatabaseName("IX_AssignmentAttempts_AssignmentId_StudentId")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(a => a.StudentId)
            .HasDatabaseName("IX_AssignmentAttempts_StudentId")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasMany(a => a.StudentAnswers)
            .WithOne(sa => sa.Attempt)
            .HasForeignKey(sa => sa.AttemptId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
