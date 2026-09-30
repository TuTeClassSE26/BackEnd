using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Assignments;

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

        builder.HasIndex(c => new { c.JobId, c.QuestionId })
            .IsUnique()
            .HasDatabaseName("IX_ExamImportQuestionCorrections_JobId_QuestionId");

        builder.HasOne(c => c.Job)
            .WithMany(j => j.Corrections)
            .HasForeignKey(c => c.JobId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
