using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Schedules;

namespace TuteClass.Infrastructure.Persistence.Configurations.Schedules;

public class LessonAttendanceStudentConfiguration : IEntityTypeConfiguration<LessonAttendanceStudent>
{
    public void Configure(EntityTypeBuilder<LessonAttendanceStudent> b)
    {
        b.ToTable("LessonAttendanceStudents");
        b.HasKey(x => new { x.LessonId, x.StudentId });
        b.HasOne(x => x.Lesson).WithMany(x => x.AttendanceStudents).HasForeignKey(x => x.LessonId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class AttendanceChangeConfiguration : IEntityTypeConfiguration<AttendanceChange>
{
    public void Configure(EntityTypeBuilder<AttendanceChange> b)
    {
        b.ToTable("AttendanceChanges");
        b.HasKey(x => x.AttendanceChangeId);
        b.Property(x => x.FromStatus).HasMaxLength(20);
        b.Property(x => x.ToStatus).HasMaxLength(20);
        b.HasIndex(x => new { x.LessonId, x.Version });
        b.HasOne<Lesson>().WithMany().HasForeignKey(x => x.LessonId).OnDelete(DeleteBehavior.Restrict);
    }
}
