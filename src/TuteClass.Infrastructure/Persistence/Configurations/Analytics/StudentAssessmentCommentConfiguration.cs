using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Analytics;

namespace TuteClass.Infrastructure.Persistence.Configurations.Analytics;

public class StudentAssessmentCommentConfiguration : IEntityTypeConfiguration<StudentAssessmentComment>
{
    public void Configure(EntityTypeBuilder<StudentAssessmentComment> builder)
    {
        builder.ToTable("StudentAssessmentComments");

        builder.HasKey(c => c.CommentId);

        builder.Property(c => c.InputHash).HasMaxLength(64).IsRequired();
        builder.Property(c => c.OutputJson).HasColumnType("jsonb").IsRequired();
        builder.Property(c => c.GeneratedAt).IsRequired();

        builder.HasIndex(c => new { c.StudentId, c.SubjectId })
            .IsUnique()
            .HasDatabaseName("UX_StudentAssessmentComments_StudentId_SubjectId")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasOne(c => c.Student)
            .WithMany()
            .HasForeignKey(c => c.StudentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(c => c.Subject)
            .WithMany()
            .HasForeignKey(c => c.SubjectId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
