using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Infrastructure.Persistence.Configurations.Assignments;

public class StudentAnswerAttachmentConfiguration : IEntityTypeConfiguration<StudentAnswerAttachment>
{
    public void Configure(EntityTypeBuilder<StudentAnswerAttachment> builder)
    {
        builder.ToTable("StudentAnswerAttachments");

        builder.HasKey(a => a.AttachmentId);

        builder.Property(a => a.FileName).HasMaxLength(255).IsRequired();
        builder.Property(a => a.OriginalName).HasMaxLength(255).IsRequired();
        builder.Property(a => a.ContentType).HasMaxLength(127).IsRequired();
        builder.Property(a => a.ObjectKey).HasMaxLength(500).IsRequired();
        builder.Property(a => a.PreviewKey).HasMaxLength(500);
        builder.Property(a => a.SizeBytes).IsRequired();

        builder.HasIndex(a => a.AnswerId)
            .HasDatabaseName("IX_StudentAnswerAttachments_AnswerId")
            .HasFilter("\"IsDeleted\" = false");
    }
}
