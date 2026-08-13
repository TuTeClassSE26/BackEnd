using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Classes;

namespace TuteClass.Infrastructure.Persistence.Configurations.Classes;

public class ClassNoteConfiguration : IEntityTypeConfiguration<ClassNote>
{
    public void Configure(EntityTypeBuilder<ClassNote> builder)
    {
        builder.ToTable("ClassNotes");

        builder.HasKey(n => n.ClassNoteId);

        builder.Property(n => n.Content).IsRequired();

        builder.HasIndex(n => new { n.ClassId, n.CreatedAt })
            .HasDatabaseName("IX_ClassNotes_ClassId_CreatedAt");

        builder.HasOne(n => n.Class)
            .WithMany(c => c.ClassNotes)
            .HasForeignKey(n => n.ClassId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(n => n.CreatedByUser)
            .WithMany()
            .HasForeignKey(n => n.CreatedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
