using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Schedules;

namespace TuteClass.Infrastructure.Persistence.Configurations.Schedules;

public class ClassSessionConfiguration : IEntityTypeConfiguration<ClassSession>
{
    public void Configure(EntityTypeBuilder<ClassSession> builder)
    {
        builder.ToTable("ClassSessions", table =>
            table.HasCheckConstraint(
                "CK_ClassSessions_Status",
                "\"Status\" IN ('Scheduled', 'Completed', 'Cancelled')"));

        builder.HasKey(s => s.SessionId);

        builder.Property(s => s.Location).HasMaxLength(255);
        builder.Property(s => s.MeetingLink).HasMaxLength(500);
        builder.Property(s => s.Status).HasMaxLength(30).IsRequired();
        builder.Property(s => s.CancellationReason).HasMaxLength(500);

        builder.HasOne(s => s.Lesson)
            .WithOne(l => l.Session)
            .HasForeignKey<Lesson>(l => l.SessionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(s => new { s.ClassId, s.StartDateTime })
            .HasDatabaseName("IX_ClassSessions_ClassId_StartDateTime")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(s => s.PatternId)
            .HasDatabaseName("IX_ClassSessions_PatternId")
            .HasFilter("\"PatternId\" IS NOT NULL AND \"IsDeleted\" = false");
    }
}
