using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Schedules;

namespace TuteClass.Infrastructure.Persistence.Configurations.Schedules;

public class ClassSessionConfiguration : IEntityTypeConfiguration<ClassSession>
{
    public void Configure(EntityTypeBuilder<ClassSession> builder)
    {
        builder.ToTable("ClassSessions");

        builder.HasKey(s => s.SessionId);

        builder.Property(s => s.Location).HasMaxLength(255);
        builder.Property(s => s.MeetingLink).HasMaxLength(500);
        builder.Property(s => s.Status).HasMaxLength(30).IsRequired();

        builder.HasMany(s => s.Lessons)
            .WithOne(l => l.Session)
            .HasForeignKey(l => l.SessionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
