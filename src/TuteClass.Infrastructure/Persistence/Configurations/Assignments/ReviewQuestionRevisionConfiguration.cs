using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Infrastructure.Persistence.Configurations.Assignments;

public sealed class ReviewQuestionRevisionConfiguration : IEntityTypeConfiguration<ReviewQuestionRevision>
{
    public void Configure(EntityTypeBuilder<ReviewQuestionRevision> b)
    {
        b.HasKey(x => new { x.QuestionId, x.QuestionVersion });
        b.Property(x => x.SnapshotHash).HasMaxLength(64).IsRequired();
        b.Property(x => x.HashProfile).HasMaxLength(100).IsRequired();
        b.HasOne<ReviewQuestionIdentity>().WithMany().HasForeignKey(x => x.QuestionId).OnDelete(DeleteBehavior.Restrict);
    }
}
