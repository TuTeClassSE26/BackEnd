using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Infrastructure.Persistence.Configurations.Assignments;

public class AssignmentQuestionConfiguration : IEntityTypeConfiguration<AssignmentQuestion>
{
    public void Configure(EntityTypeBuilder<AssignmentQuestion> builder)
    {
        builder.ToTable("AssignmentQuestions");

        builder.HasKey(q => q.QuestionId);

        builder.Property(q => q.QuestionType).HasMaxLength(30).IsRequired();
        builder.Property(q => q.Content).IsRequired();
        builder.Property(q => q.Score).HasPrecision(5, 2);
        builder.Property(q => q.CognitiveLevel).HasConversion<string>().HasMaxLength(20);
        builder.Property(q => q.TagSource).HasConversion<string>().HasMaxLength(20);
        builder.Property(q => q.TagConfidence).HasPrecision(4, 3);
        builder.Property(q => q.TagConfirmed).HasDefaultValue(false);
        builder.Property(q => q.MatchingText).HasMaxLength(200);

        builder.HasOne(q => q.CurriculumNode)
            .WithMany()
            .HasForeignKey(q => q.CurriculumNodeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(q => q.CurriculumNodeId)
            .HasDatabaseName("IX_AssignmentQuestions_CurriculumNodeId");

        builder.HasIndex(q => new { q.AssignmentId, q.OrderIndex })
            .HasDatabaseName("IX_AssignmentQuestions_AssignmentId_OrderIndex")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasMany(q => q.Options)
            .WithOne(o => o.Question)
            .HasForeignKey(o => o.QuestionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(q => q.QuestionTopics)
            .WithOne(qt => qt.Question)
            .HasForeignKey(qt => qt.QuestionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(q => q.StudentAnswers)
            .WithOne(a => a.Question)
            .HasForeignKey(a => a.QuestionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
