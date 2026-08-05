using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Infrastructure.Persistence.Configurations.Users;

public class StudentProfileConfiguration : IEntityTypeConfiguration<StudentProfile>
{
    public void Configure(EntityTypeBuilder<StudentProfile> builder)
    {
        builder.ToTable("StudentProfiles");

        builder.HasKey(s => s.StudentId);

        builder.Property(s => s.SchoolName).HasMaxLength(255);
        builder.Property(s => s.ParentName).HasMaxLength(255);
        builder.Property(s => s.ParentPhone).HasMaxLength(20);

        builder.HasIndex(s => s.UserId)
            .IsUnique()
            .HasDatabaseName("UX_StudentProfiles_UserId")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasMany(s => s.ClassStudents)
            .WithOne(cs => cs.Student)
            .HasForeignKey(cs => cs.StudentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(s => s.Attendances)
            .WithOne(a => a.Student)
            .HasForeignKey(a => a.StudentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(s => s.AssignmentSubmissions)
            .WithOne(sub => sub.Student)
            .HasForeignKey(sub => sub.StudentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(s => s.AssignmentAttempts)
            .WithOne(at => at.Student)
            .HasForeignKey(at => at.StudentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(s => s.TuitionInvoices)
            .WithOne(i => i.Student)
            .HasForeignKey(i => i.StudentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(s => s.StudentTopicPerformances)
            .WithOne(p => p.Student)
            .HasForeignKey(p => p.StudentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(s => s.StudentRiskAlerts)
            .WithOne(a => a.Student)
            .HasForeignKey(a => a.StudentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
