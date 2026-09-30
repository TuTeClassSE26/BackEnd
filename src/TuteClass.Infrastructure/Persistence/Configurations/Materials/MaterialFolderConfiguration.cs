using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Materials;

namespace TuteClass.Infrastructure.Persistence.Configurations.Materials;

public sealed class MaterialFolderConfiguration : IEntityTypeConfiguration<MaterialFolder>
{
    public void Configure(EntityTypeBuilder<MaterialFolder> b)
    {
        b.ToTable("MaterialFolders");
        b.HasKey(x => x.FolderId);
        b.Property(x => x.Name).HasMaxLength(255).IsRequired();
        b.Property(x => x.NormalizedName).HasMaxLength(255).IsRequired();
        b.HasOne(x => x.Owner).WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Parent).WithMany().HasForeignKey(x => x.ParentFolderId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.OwnerId, x.ParentFolderId, x.NormalizedName }).IsUnique().HasFilter("\"IsDeleted\" = false AND \"ParentFolderId\" IS NOT NULL");
        b.HasIndex(x => new { x.OwnerId, x.NormalizedName }).IsUnique().HasFilter("\"IsDeleted\" = false AND \"ParentFolderId\" IS NULL");
    }
}
