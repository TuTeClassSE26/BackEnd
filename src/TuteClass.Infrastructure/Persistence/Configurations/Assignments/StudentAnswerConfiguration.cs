using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Infrastructure.Persistence.Configurations.Assignments;

public class StudentAnswerConfiguration : IEntityTypeConfiguration<StudentAnswer>
{
    public void Configure(EntityTypeBuilder<StudentAnswer> builder)
    {
        builder.ToTable("StudentAnswers");

        builder.HasKey(a => a.AnswerId);

        builder.Property(a => a.AnswerText);
        builder.Property(a => a.Score).HasPrecision(5, 2);
        builder.Property(a => a.Feedback);
        builder.Property(a => a.AiSuggestedScore).HasPrecision(5, 2);
        builder.Property(a => a.AiFeedbackJson).HasColumnType("jsonb");
        builder.Property(a => a.GradingStatus).HasMaxLength(50).HasDefaultValue("UNGRADED");
        builder.Property(a => a.GradedBy).HasMaxLength(50);

        builder.HasIndex(a => new { a.AttemptId, a.QuestionId })
            .IsUnique()
            .HasDatabaseName("UX_StudentAnswers_AttemptId_QuestionId")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasMany(a => a.Attachments)
            .WithOne(attachment => attachment.Answer)
            .HasForeignKey(attachment => attachment.AnswerId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
