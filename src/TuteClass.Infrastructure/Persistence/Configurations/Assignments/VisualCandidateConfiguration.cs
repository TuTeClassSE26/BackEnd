using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Infrastructure.Persistence.Configurations.Assignments;

public sealed class VisualCandidateConfiguration : IEntityTypeConfiguration<VisualCandidate>
{
    public void Configure(EntityTypeBuilder<VisualCandidate> b)
    {
        b.HasKey(x => x.OperationId);
        b.HasOne<VisualOperation>().WithOne().HasForeignKey<VisualCandidate>(x => x.OperationId).OnDelete(DeleteBehavior.Restrict);
    }
}
