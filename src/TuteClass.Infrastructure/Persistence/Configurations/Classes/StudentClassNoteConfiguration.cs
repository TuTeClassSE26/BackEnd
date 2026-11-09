using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Classes;

namespace TuteClass.Infrastructure.Persistence.Configurations.Classes;

public class StudentClassNoteConfiguration : IEntityTypeConfiguration<StudentClassNote>
{
    public void Configure(EntityTypeBuilder<StudentClassNote> builder)
    {
        builder.ToTable("StudentClassNotes");
        builder.HasKey(n => n.NoteId);
        builder.Property(n => n.Title).HasMaxLength(120).IsRequired();
        builder.Property(n => n.Content).HasMaxLength(500).IsRequired();

        builder.HasIndex(n => new { n.ClassId, n.StudentId, n.CreatedAt })
            .HasDatabaseName("IX_StudentClassNotes_ClassId_StudentId_CreatedAt");

        builder.HasOne(n => n.Class)
            .WithMany()
            .HasForeignKey(n => n.ClassId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(n => n.Student)
            .WithMany()
            .HasForeignKey(n => n.StudentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
