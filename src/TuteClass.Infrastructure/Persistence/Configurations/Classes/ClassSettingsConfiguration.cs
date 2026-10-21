using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Enums;

namespace TuteClass.Infrastructure.Persistence.Configurations.Classes;

public class ClassSettingsConfiguration : IEntityTypeConfiguration<ClassSettings>
{
    public void Configure(EntityTypeBuilder<ClassSettings> builder)
    {
        builder.ToTable("ClassSettings");

        builder.HasKey(s => s.ClassId);
        builder.Property(s => s.TuitionCycleMonths).HasDefaultValue(1);
        builder.Property(s => s.TuitionCycleSessions).HasDefaultValue(8);
        builder.Property(s => s.TuitionStartMonth).HasDefaultValue(1);
        builder.Property(s => s.TuitionStartDate).HasColumnType("date");
        builder.Property(s => s.TuitionEndDate).HasColumnType("date");

        builder.Property(s => s.RequireStudentApproval)
            .IsRequired()
            .HasDefaultValue(false);

        builder.Property(s => s.AllowStudentLeave)
            .IsRequired()
            .HasDefaultValue(true);

        builder.Property(s => s.AllowFeedActivity)
            .IsRequired()
            .HasDefaultValue(true);

        builder.Property(s => s.SessionDurationMinutes)
            .IsRequired()
            .HasDefaultValue(TeachingScheduleDefaults.DefaultSessionDurationMinutes);

        builder.HasOne(s => s.Class)
            .WithOne(c => c.ClassSettings)
            .HasForeignKey<ClassSettings>(s => s.ClassId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
