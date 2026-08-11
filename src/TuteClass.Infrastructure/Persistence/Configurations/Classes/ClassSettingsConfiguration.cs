using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Classes;

namespace TuteClass.Infrastructure.Persistence.Configurations.Classes;

public class ClassSettingsConfiguration : IEntityTypeConfiguration<ClassSettings>
{
    public void Configure(EntityTypeBuilder<ClassSettings> builder)
    {
        builder.ToTable("ClassSettings");

        builder.HasKey(s => s.ClassId);

        builder.Property(s => s.RequireStudentApproval)
            .IsRequired()
            .HasDefaultValue(false);

        builder.Property(s => s.AllowStudentLeave)
            .IsRequired()
            .HasDefaultValue(true);

        builder.Property(s => s.AllowStudentViewGrades)
            .IsRequired()
            .HasDefaultValue(false);

        builder.Property(s => s.AllowFeedActivity)
            .IsRequired()
            .HasDefaultValue(true);

        builder.HasOne(s => s.Class)
            .WithOne(c => c.ClassSettings)
            .HasForeignKey<ClassSettings>(s => s.ClassId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
