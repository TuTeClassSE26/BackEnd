using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Schedules;

namespace TuteClass.Infrastructure.Persistence.Configurations.Schedules;

public class LessonConfiguration : IEntityTypeConfiguration<Lesson>
{
    public void Configure(EntityTypeBuilder<Lesson> builder)
    {
        builder.ToTable("Lessons");

        builder.HasKey(l => l.LessonId);
        builder.Property(l => l.AttendanceVersion).IsConcurrencyToken();

        builder.Property(l => l.Title).HasMaxLength(255).IsRequired();
        builder.Property(l => l.ContentSummary);
        builder.Property(l => l.TeacherNote);

        builder.HasIndex(l => l.SessionId)
            .IsUnique()
            .HasDatabaseName("UX_Lessons_SessionId")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasMany(l => l.Attendances)
            .WithOne(a => a.Lesson)
            .HasForeignKey(a => a.LessonId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(l => l.LearningMaterials)
            .WithOne(m => m.Lesson)
            .HasForeignKey(m => m.LessonId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(l => l.Assignments)
            .WithOne(a => a.Lesson)
            .HasForeignKey(a => a.LessonId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(l => l.Comments)
            .WithOne(c => c.Lesson)
            .HasForeignKey(c => c.LessonId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
