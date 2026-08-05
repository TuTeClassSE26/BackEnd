using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.QuestionBank;

namespace TuteClass.Infrastructure.Persistence.Configurations.QuestionBank;

public class QuestionBankItemConfiguration : IEntityTypeConfiguration<QuestionBankItem>
{
    public void Configure(EntityTypeBuilder<QuestionBankItem> builder)
    {
        builder.ToTable("QuestionBankItems");

        builder.HasKey(q => q.BankItemId);

        builder.Property(q => q.Title).HasMaxLength(255).IsRequired();
        builder.Property(q => q.Description);
        builder.Property(q => q.AssignmentType).HasMaxLength(50);
        builder.Property(q => q.Rubric);
        builder.Property(q => q.TotalScore).HasPrecision(5, 2);
        builder.Property(q => q.AIGenerated)
            .HasColumnName("AI_Generated");

        builder.HasIndex(q => q.TeacherId)
            .HasDatabaseName("IX_QuestionBankItems_TeacherId")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(q => new { q.TeacherId, q.SubjectId })
            .HasDatabaseName("IX_QuestionBankItems_TeacherId_SubjectId")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasMany(q => q.Attachments)
            .WithOne(a => a.BankItem)
            .HasForeignKey(a => a.BankItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(q => q.Questions)
            .WithOne(q => q.BankItem)
            .HasForeignKey(q => q.BankItemId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
