using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Infrastructure.Persistence.Configurations.Assignments;

public sealed class ExamViolationConfiguration : IEntityTypeConfiguration<ExamViolation>
{
    public void Configure(EntityTypeBuilder<ExamViolation> builder)
    {
        builder.ToTable("ExamViolations", table =>
            table.HasCheckConstraint("CK_ExamViolations_MetadataLength", "\"Metadata\" IS NULL OR octet_length(\"Metadata\") <= 2048"));
        builder.HasKey(v => v.Id);
        builder.HasQueryFilter(v => !v.Attempt.IsDeleted);
        builder.Property(v => v.Type).HasMaxLength(30).IsRequired();
        builder.Property(v => v.RepresentativeType).HasMaxLength(30);
        builder.HasOne<ExamViolation>().WithMany().HasForeignKey(v => v.CountedViolationId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(v => v.Metadata).HasMaxLength(2048);
        builder.Property(v => v.ResultAction).HasMaxLength(30).IsRequired();
        builder.Property(v => v.ResultSessionStatus).HasMaxLength(30).IsRequired();
        builder.Property(v => v.ResultSubmitReason).HasMaxLength(30);
        builder.HasOne(v => v.Attempt).WithMany().HasForeignKey(v => v.AttemptId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(v => new { v.AttemptId, v.IdempotencyKey }).IsUnique();
        builder.HasIndex(v => new { v.AttemptId, v.OccurredAt });
        builder.HasIndex(v => new { v.AttemptId, v.IncidentId, v.OccurredAt }).HasFilter("\"IsCounted\" = true");
        // All composite indexes start with AttemptId, so a separate FK index is redundant.
    }
}
