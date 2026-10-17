using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Infrastructure.Persistence.Configurations.Assignments;

public sealed class VisualOperationConfiguration : IEntityTypeConfiguration<VisualOperation>
{
    public void Configure(EntityTypeBuilder<VisualOperation> b)
    {
        b.HasKey(x => x.OperationId);
        b.HasIndex(x => x.VisualJobId).IsUnique();
        b.HasIndex(x => x.IdempotencyKey).IsUnique();
        b.HasIndex(x => new { x.VisualId, x.VisualVersion }).IsUnique();
        b.Property(x => x.IdempotencyKey).HasMaxLength(200).IsRequired();
        b.Property(x => x.ConcurrencyToken).IsConcurrencyToken();
        b.HasOne<ReviewQuestionRevision>().WithMany().HasForeignKey(x => new { x.QuestionId, x.QuestionVersion }).OnDelete(DeleteBehavior.Restrict);
    }
}
