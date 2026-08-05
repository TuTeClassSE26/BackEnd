using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Subjects;

namespace TuteClass.Infrastructure.Persistence.Configurations.Subjects;

public class SubjectConfiguration : IEntityTypeConfiguration<Subject>
{
    public void Configure(EntityTypeBuilder<Subject> builder)
    {
        builder.ToTable("Subjects");

        builder.HasKey(s => s.SubjectId);

        builder.Property(s => s.SubjectName).HasMaxLength(255).IsRequired();
        builder.Property(s => s.NormalizedName).HasMaxLength(255).IsRequired();
        builder.Property(s => s.Description);
        builder.Property(s => s.Status).HasMaxLength(30).IsRequired();

        builder.HasIndex(s => s.NormalizedName)
            .IsUnique()
            .HasDatabaseName("UX_Subjects_NormalizedName")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasMany(s => s.Classes)
            .WithOne(c => c.Subject)
            .HasForeignKey(c => c.SubjectId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(s => s.TeacherSubjects)
            .WithOne(ts => ts.Subject)
            .HasForeignKey(ts => ts.SubjectId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(s => s.Topics)
            .WithOne(t => t.Subject)
            .HasForeignKey(t => t.SubjectId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(s => s.ApprovedSubjectRequests)
            .WithOne(r => r.ApprovedSubject)
            .HasForeignKey(r => r.ApprovedSubjectId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(s => s.QuestionBankItems)
            .WithOne(q => q.Subject)
            .HasForeignKey(q => q.SubjectId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
