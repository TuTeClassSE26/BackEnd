using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Infrastructure.Persistence.Configurations.Assignments;

public sealed class AssignmentFolderConfiguration : IEntityTypeConfiguration<AssignmentFolder>
{
    public void Configure(EntityTypeBuilder<AssignmentFolder> builder)
    {
        builder.ToTable("AssignmentFolders", table => table.HasCheckConstraint(
            "CK_AssignmentFolders_NotOwnParent", "\"ParentFolderId\" IS NULL OR \"ParentFolderId\" <> \"FolderId\""));
        builder.HasKey(f => f.FolderId);
        builder.Property(f => f.Name).HasMaxLength(255).IsRequired();
        builder.Property(f => f.NormalizedName).HasMaxLength(255).IsRequired();
        builder.Property(f => f.ConcurrencyToken).IsConcurrencyToken();
        builder.HasOne(f => f.Teacher).WithMany().HasForeignKey(f => f.TeacherId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(f => f.ParentFolder).WithMany().HasForeignKey(f => f.ParentFolderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(f => new { f.TeacherId, f.NormalizedName })
            .IsUnique().HasDatabaseName("UX_AssignmentFolders_RootName")
            .HasFilter("\"IsDeleted\" = false AND \"ParentFolderId\" IS NULL");
        builder.HasIndex(f => new { f.TeacherId, f.ParentFolderId, f.NormalizedName })
            .IsUnique().HasDatabaseName("UX_AssignmentFolders_ChildName")
            .HasFilter("\"IsDeleted\" = false AND \"ParentFolderId\" IS NOT NULL");
    }
}
