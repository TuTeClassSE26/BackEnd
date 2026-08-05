using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.QuestionBank;

namespace TuteClass.Infrastructure.Persistence.Configurations.QuestionBank;

public class QuestionBankQuestionConfiguration : IEntityTypeConfiguration<QuestionBankQuestion>
{
    public void Configure(EntityTypeBuilder<QuestionBankQuestion> builder)
    {
        builder.ToTable("QuestionBankQuestions");

        builder.HasKey(q => q.BankQuestionId);

        builder.Property(q => q.QuestionType).HasMaxLength(30).IsRequired();
        builder.Property(q => q.Content).IsRequired();
        builder.Property(q => q.Score).HasPrecision(5, 2);

        builder.HasIndex(q => new { q.BankItemId, q.OrderIndex })
            .HasDatabaseName("IX_QuestionBankQuestions_BankItemId_OrderIndex")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasMany(q => q.Options)
            .WithOne(o => o.BankQuestion)
            .HasForeignKey(o => o.BankQuestionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
