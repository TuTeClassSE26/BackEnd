using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Classes;

namespace TuteClass.Infrastructure.Persistence.Configurations.Classes;

public class ClassEntityConfiguration : IEntityTypeConfiguration<ClassEntity>
{
    public void Configure(EntityTypeBuilder<ClassEntity> builder)
    {
        builder.ToTable("Classes");

        builder.HasKey(c => c.ClassId);

        builder.Property(c => c.ClassName).HasMaxLength(255).IsRequired();
        builder.Property(c => c.NormalizedClassName).HasMaxLength(255).IsRequired();
        builder.Property(c => c.ImageUrl).HasMaxLength(1000);
        builder.Property(c => c.GradeLevel).HasMaxLength(20).IsRequired();
        builder.Property(c => c.Description);
        builder.Property(c => c.FeeType).HasMaxLength(30).IsRequired();
        builder.Property(c => c.FeeAmount).HasPrecision(12, 2);
        builder.Property(c => c.Status).HasMaxLength(30).IsRequired();
        builder.Property(c => c.CancelReason).HasMaxLength(500);

        builder.HasOne(c => c.Term)
            .WithMany(t => t.Classes)
            .HasForeignKey(c => c.TermId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(c => c.TermId)
            .HasDatabaseName("IX_Classes_TermId")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasOne(c => c.ClassSettings)
            .WithOne(s => s.Class)
            .HasForeignKey<ClassSettings>(s => s.ClassId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(c => c.GradeLevel)
            .HasDatabaseName("IX_Classes_GradeLevel")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(c => new { c.TeacherId, c.NormalizedClassName })
            .IsUnique()
            .HasDatabaseName("UX_Classes_TeacherId_NormalizedClassName")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(c => c.TeacherId)
            .HasDatabaseName("IX_Classes_TeacherId")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(c => c.SubjectId)
            .HasDatabaseName("IX_Classes_SubjectId")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasMany(c => c.ClassStudents)
            .WithOne(cs => cs.Class)
            .HasForeignKey(cs => cs.ClassId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(c => c.ClassInvitations)
            .WithOne(i => i.Class)
            .HasForeignKey(i => i.ClassId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(c => c.SchedulePatterns)
            .WithOne(p => p.Class)
            .HasForeignKey(p => p.ClassId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(c => c.ClassSessions)
            .WithOne(s => s.Class)
            .HasForeignKey(s => s.ClassId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(c => c.Assignments)
            .WithOne(a => a.Class)
            .HasForeignKey(a => a.ClassId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(c => c.LearningMaterials)
            .WithOne(m => m.Class)
            .HasForeignKey(m => m.ClassId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(c => c.TuitionInvoices)
            .WithOne(i => i.Class)
            .HasForeignKey(i => i.ClassId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(c => c.StudentRiskAlerts)
            .WithOne(a => a.Class)
            .HasForeignKey(a => a.ClassId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(c => c.ChatConversations)
            .WithOne(conversation => conversation.Class)
            .HasForeignKey(conversation => conversation.ClassId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
