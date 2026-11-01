using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Subjects;

namespace TuteClass.Infrastructure.Persistence.Configurations.Curriculum;

public class CurriculumNodeConfiguration : IEntityTypeConfiguration<CurriculumNode>
{
    public void Configure(EntityTypeBuilder<CurriculumNode> builder)
    {
        builder.ToTable("CurriculumNodes");

        builder.HasKey(node => node.CurriculumNodeId);

        builder.Property(node => node.GradeLevel).HasMaxLength(30).IsRequired();
        builder.Property(node => node.NodeType).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(node => node.Code).HasMaxLength(80).IsRequired();
        builder.Property(node => node.Name).HasMaxLength(255).IsRequired();
        builder.Property(node => node.Requirement).HasMaxLength(2000);
        builder.Property(node => node.RequirementLevel).HasMaxLength(20);
        builder.Property(node => node.ProgramLabel).HasMaxLength(100);

        builder.HasIndex(node => node.Code)
            .IsUnique()
            .HasDatabaseName("UX_CurriculumNodes_Code")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(node => new { node.SubjectId, node.GradeLevel, node.TextbookSeriesId, node.ParentId, node.SortOrder })
            .HasDatabaseName("IX_CurriculumNodes_Tree");

        builder.HasOne<Subject>()
            .WithMany()
            .HasForeignKey(node => node.SubjectId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<TextbookSeries>()
            .WithMany()
            .HasForeignKey(node => node.TextbookSeriesId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<CurriculumNode>()
            .WithMany()
            .HasForeignKey(node => node.ParentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
