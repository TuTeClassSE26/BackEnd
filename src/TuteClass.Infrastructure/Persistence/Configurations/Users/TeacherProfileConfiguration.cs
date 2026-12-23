using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Infrastructure.Persistence.Configurations.Users;

public class TeacherProfileConfiguration : IEntityTypeConfiguration<TeacherProfile>
{
    public void Configure(EntityTypeBuilder<TeacherProfile> builder)
    {
        builder.ToTable("TeacherProfiles");

        builder.HasKey(t => t.TeacherId);

        builder.Property(t => t.Bio);
        builder.Property(t => t.BankAccountNumber).HasMaxLength(50);
        builder.Property(t => t.BankName).HasMaxLength(100);
        builder.Property(t => t.BankAccountHolderName).HasMaxLength(255);

        builder.Property(t => t.TeachingWindowStart)
            .IsRequired()
            .HasColumnType("time")
            .HasDefaultValue(TeachingScheduleDefaults.DefaultTeachingWindowStart);

        builder.Property(t => t.TeachingWindowEnd)
            .IsRequired()
            .HasColumnType("time")
            .HasDefaultValue(TeachingScheduleDefaults.DefaultTeachingWindowEnd);

        builder.HasIndex(t => t.UserId)
            .IsUnique()
            .HasDatabaseName("UX_TeacherProfiles_UserId")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasMany(t => t.Classes)
            .WithOne(c => c.Teacher)
            .HasForeignKey(c => c.TeacherId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(t => t.TeacherSubjects)
            .WithOne(ts => ts.Teacher)
            .HasForeignKey(ts => ts.TeacherId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(t => t.SubjectRequests)
            .WithOne(r => r.RequestedByTeacher)
            .HasForeignKey(r => r.RequestedByTeacherId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(t => t.QuestionBankItems)
            .WithOne(q => q.Teacher)
            .HasForeignKey(q => q.TeacherId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(t => t.Assignments)
            .WithOne(a => a.CreatedByTeacher)
            .HasForeignKey(a => a.CreatedByTeacherId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(t => t.Grades)
            .WithOne(g => g.GradedByTeacher)
            .HasForeignKey(g => g.GradedByTeacherId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
