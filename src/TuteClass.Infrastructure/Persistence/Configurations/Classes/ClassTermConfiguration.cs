using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Classes;

namespace TuteClass.Infrastructure.Persistence.Configurations.Classes;

public sealed class ClassTermConfiguration : IEntityTypeConfiguration<ClassTerm>
{
    public void Configure(EntityTypeBuilder<ClassTerm> builder)
    {
        builder.ToTable("ClassTerms");
        builder.HasKey(t => t.TermId);

        builder.Property(t => t.Name).HasMaxLength(120).IsRequired();
        builder.Property(t => t.NormalizedName).HasMaxLength(120).IsRequired();

        builder.HasOne(t => t.Teacher)
            .WithMany()
            .HasForeignKey(t => t.TeacherId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(t => new { t.TeacherId, t.NormalizedName })
            .IsUnique()
            .HasDatabaseName("UX_ClassTerms_TeacherId_NormalizedName")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(t => new { t.TeacherId, t.StartDate })
            .HasDatabaseName("IX_ClassTerms_TeacherId_StartDate")
            .HasFilter("\"IsDeleted\" = false");
    }
}
