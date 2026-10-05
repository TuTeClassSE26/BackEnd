using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Schedules;

namespace TuteClass.Infrastructure.Persistence.Configurations.Schedules;

public class AttendanceConfiguration : IEntityTypeConfiguration<Attendance>
{
    public void Configure(EntityTypeBuilder<Attendance> builder)
    {
        builder.ToTable("Attendance", t => t.HasCheckConstraint("CK_Attendance_Status", "\"Status\" IN ('Present', 'Absent')"));

        builder.HasKey(a => a.AttendanceId);

        builder.Property(a => a.Status).HasMaxLength(20).IsRequired();
        builder.Property(a => a.Reason);

        builder.HasIndex(a => new { a.LessonId, a.StudentId })
            .IsUnique()
            .HasDatabaseName("UX_Attendance_LessonId_StudentId")
            .HasFilter("\"IsDeleted\" = false");
    }
}
