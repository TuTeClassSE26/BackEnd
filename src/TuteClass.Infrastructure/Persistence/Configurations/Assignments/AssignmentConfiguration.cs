using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Infrastructure.Persistence.Configurations.Assignments;

public class AssignmentConfiguration : IEntityTypeConfiguration<Assignment>
{
    public void Configure(EntityTypeBuilder<Assignment> builder)
    {
        builder.ToTable("Assignments");

        builder.HasKey(a => a.AssignmentId);
        // Preserve the unfiltered owner FK index for non-bank queries and FK checks.
        builder.HasIndex(a => a.CreatedByTeacherId);
        builder.Property(a => a.ConcurrencyToken).IsConcurrencyToken();
        builder.Property(a => a.IsRemovedFromBank).HasDefaultValue(false);
        builder.HasOne(a => a.Folder).WithMany().HasForeignKey(a => a.FolderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(a => new { a.CreatedByTeacherId, a.FolderId, a.CreatedAt, a.AssignmentId })
            .HasDatabaseName("IX_Assignments_BankListing")
            .HasFilter("\"IsDeleted\" = false AND \"IsRemovedFromBank\" = false");

        builder.Property(a => a.Title).HasMaxLength(255).IsRequired();
        builder.Property(a => a.Description);
        builder.Property(a => a.AssignmentType).HasMaxLength(50);
        builder.Property(a => a.AIGenerated)
            .HasColumnName("AI_Generated");
        builder.Property(a => a.TotalScore).HasPrecision(5, 2);
        builder.Property(a => a.Status).HasMaxLength(30).IsRequired();

        builder.HasIndex(a => new { a.ClassId, a.Deadline })
            .HasDatabaseName("IX_Assignments_ClassId_Deadline")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(a => new { a.ClassId, a.IsExam })
            .HasDatabaseName("IX_Assignments_ClassId_IsExam")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(a => a.SourceBankItemId)
            .HasDatabaseName("IX_Assignments_SourceBankItemId")
            .HasFilter("\"SourceBankItemId\" IS NOT NULL AND \"IsDeleted\" = false");

        builder.HasIndex(a => new { a.ClassId, a.SessionId })
            .HasDatabaseName("IX_Assignments_ClassId_SessionId")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasOne(a => a.Session)
            .WithMany()
            .HasForeignKey(a => a.SessionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(a => a.SourceAssignment)
            .WithMany()
            .HasForeignKey(a => a.SourceAssignmentId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(a => a.SourceAssignmentId)
            .HasDatabaseName("IX_Assignments_SourceAssignmentId")
            .HasFilter("\"SourceAssignmentId\" IS NOT NULL");

        builder.HasOne(a => a.SourceBankItem)
            .WithMany(q => q.SourceAssignments)
            .HasForeignKey(a => a.SourceBankItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(a => a.Attachments)
            .WithOne(at => at.Assignment)
            .HasForeignKey(at => at.AssignmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(a => a.Questions)
            .WithOne(q => q.Assignment)
            .HasForeignKey(q => q.AssignmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(a => a.Submissions)
            .WithOne(s => s.Assignment)
            .HasForeignKey(s => s.AssignmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(a => a.Attempts)
            .WithOne(at => at.Assignment)
            .HasForeignKey(at => at.AssignmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(a => a.Comments)
            .WithOne(c => c.Assignment)
            .HasForeignKey(c => c.AssignmentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
