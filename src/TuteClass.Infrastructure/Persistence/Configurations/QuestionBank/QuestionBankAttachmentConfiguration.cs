using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.QuestionBank;

namespace TuteClass.Infrastructure.Persistence.Configurations.QuestionBank;

public class QuestionBankAttachmentConfiguration : IEntityTypeConfiguration<QuestionBankAttachment>
{
    public void Configure(EntityTypeBuilder<QuestionBankAttachment> builder)
    {
        builder.ToTable("QuestionBankAttachments");

        builder.HasKey(a => a.BankAttachmentId);

        builder.Property(a => a.FileUrl).HasMaxLength(500).IsRequired();
        builder.Property(a => a.FileName).HasMaxLength(255).IsRequired();
        builder.Property(a => a.FileType).HasMaxLength(50).IsRequired();

        builder.HasIndex(a => a.BankItemId)
            .HasDatabaseName("IX_QuestionBankAttachments_BankItemId")
            .HasFilter("\"IsDeleted\" = false");
    }
}
