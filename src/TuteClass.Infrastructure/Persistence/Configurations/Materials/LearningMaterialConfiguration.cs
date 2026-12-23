using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Materials;

namespace TuteClass.Infrastructure.Persistence.Configurations.Materials;

public class LearningMaterialConfiguration : IEntityTypeConfiguration<LearningMaterial>
{
    public void Configure(EntityTypeBuilder<LearningMaterial> builder)
    {
        builder.ToTable("LearningMaterials");

        builder.HasKey(m => m.MaterialId);
        builder.HasOne(m => m.Folder).WithMany().HasForeignKey(m => m.FolderId).OnDelete(DeleteBehavior.Restrict);

        builder.Property(m => m.Title).HasMaxLength(255).IsRequired();
        builder.Property(m => m.FileName).HasMaxLength(255);
        builder.Property(m => m.FileUrl).HasMaxLength(500).IsRequired();
        builder.Property(m => m.MaterialType).HasMaxLength(50).IsRequired();
        builder.Property(m => m.ContentType).HasMaxLength(150);
        builder.Property(m => m.StorageBucket).HasMaxLength(255);
        builder.Property(m => m.ExtractedText);
        builder.Property(m => m.Summary);
    }
}
