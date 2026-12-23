using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Curriculum;

namespace TuteClass.Infrastructure.Persistence.Configurations.Assignments;

public sealed class ExamImportQuestionCorrectionConfiguration : IEntityTypeConfiguration<ExamImportQuestionCorrection>
{
    public void Configure(EntityTypeBuilder<ExamImportQuestionCorrection> builder)
    {
        builder.ToTable("ExamImportQuestionCorrections");

        builder.HasKey(c => c.CorrectionId);

        builder.Property(c => c.QuestionId).IsRequired();
        builder.Property(c => c.Content).IsRequired();
        builder.Property(c => c.QuestionType).HasMaxLength(30).IsRequired();
        builder.Property(c => c.Score).HasPrecision(5, 2);
        builder.Property(c => c.ChoicesJson).IsRequired();
        builder.Property(c => c.Explanation);
        builder.Property(c => c.Rubric);
        builder.Property(c => c.CognitiveLevel).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.TagSource).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.TagConfidence).HasPrecision(4, 3);
        builder.Property(c => c.TagConfirmed).HasDefaultValue(false);

        builder.HasOne<CurriculumNode>()
            .WithMany()
            .HasForeignKey(c => c.CurriculumNodeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(c => new { c.JobId, c.QuestionId })
            .IsUnique()
            .HasDatabaseName("IX_ExamImportQuestionCorrections_JobId_QuestionId");

        builder.HasOne(c => c.Job)
            .WithMany(j => j.Corrections)
            .HasForeignKey(c => c.JobId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
