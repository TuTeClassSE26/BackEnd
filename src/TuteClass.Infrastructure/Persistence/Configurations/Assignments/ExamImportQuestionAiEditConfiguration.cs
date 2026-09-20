using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Infrastructure.Persistence.Configurations.Assignments;

public sealed class ExamImportQuestionAiEditConfiguration : IEntityTypeConfiguration<ExamImportQuestionAiEdit>
{
    public void Configure(EntityTypeBuilder<ExamImportQuestionAiEdit> builder)
    {
        builder.ToTable("ExamImportQuestionAiEdits");

        builder.HasKey(edit => edit.EditId);

        builder.Property(edit => edit.QuestionId).IsRequired();
        builder.Property(edit => edit.Prompt).IsRequired();
        builder.Property(edit => edit.RequestJson).IsRequired();
        builder.Property(edit => edit.Status).HasMaxLength(30).IsRequired();
        builder.Property(edit => edit.ErrorMessage).HasMaxLength(2000);

        builder.HasIndex(edit => new { edit.JobId, edit.CreatedAt })
            .HasDatabaseName("IX_ExamImportQuestionAiEdits_JobId_CreatedAt");

        builder.HasOne(edit => edit.Job)
            .WithMany(job => job.AiEdits)
            .HasForeignKey(edit => edit.JobId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
