using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.QuestionBank;

namespace TuteClass.Infrastructure.Persistence.Configurations.QuestionBank;

public class QuestionBankQuestionOptionConfiguration : IEntityTypeConfiguration<QuestionBankQuestionOption>
{
    public void Configure(EntityTypeBuilder<QuestionBankQuestionOption> builder)
    {
        builder.ToTable("QuestionBankQuestionOptions");

        builder.HasKey(o => o.BankOptionId);

        builder.Property(o => o.Content).IsRequired();

        builder.HasIndex(o => o.BankQuestionId)
            .HasDatabaseName("IX_QuestionBankQuestionOptions_BankQuestionId")
            .HasFilter("\"IsDeleted\" = false");
    }
}
