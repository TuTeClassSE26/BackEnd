using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Classes;

namespace TuteClass.Infrastructure.Persistence.Configurations.Classes;

public class ClassStudentConfiguration : IEntityTypeConfiguration<ClassStudent>
{
    public void Configure(EntityTypeBuilder<ClassStudent> builder)
    {
        builder.ToTable("ClassStudents");

        builder.HasKey(cs => cs.ClassStudentId);

        builder.Property(cs => cs.Status).HasMaxLength(30).IsRequired();

        builder.HasIndex(cs => new { cs.ClassId, cs.StudentId })
            .IsUnique()
            .HasDatabaseName("UX_ClassStudents_ClassId_StudentId")
            .HasFilter("\"IsDeleted\" = false");
    }
}
