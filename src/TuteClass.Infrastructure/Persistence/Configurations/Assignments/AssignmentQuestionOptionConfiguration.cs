using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Infrastructure.Persistence.Configurations.Assignments;

public class AssignmentQuestionOptionConfiguration : IEntityTypeConfiguration<AssignmentQuestionOption>
{
    public void Configure(EntityTypeBuilder<AssignmentQuestionOption> builder)
    {
        builder.ToTable("AssignmentQuestionOptions");

        builder.HasKey(o => o.OptionId);

        builder.Property(o => o.Content).IsRequired();

        builder.HasIndex(o => o.QuestionId)
            .HasDatabaseName("IX_AssignmentQuestionOptions_QuestionId")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasMany(o => o.SelectedAnswers)
            .WithOne(a => a.SelectedOption)
            .HasForeignKey(a => a.SelectedOptionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
