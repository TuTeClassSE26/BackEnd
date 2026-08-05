using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Infrastructure.Persistence.Configurations.Assignments;

public class AssignmentAttachmentConfiguration : IEntityTypeConfiguration<AssignmentAttachment>
{
    public void Configure(EntityTypeBuilder<AssignmentAttachment> builder)
    {
        builder.ToTable("AssignmentAttachments");

        builder.HasKey(a => a.AttachmentId);

        builder.Property(a => a.FileUrl).HasMaxLength(500).IsRequired();
        builder.Property(a => a.FileName).HasMaxLength(255).IsRequired();
        builder.Property(a => a.FileType).HasMaxLength(50).IsRequired();

        builder.HasIndex(a => a.AssignmentId)
            .HasDatabaseName("IX_AssignmentAttachments_AssignmentId")
            .HasFilter("\"IsDeleted\" = false");
    }
}
