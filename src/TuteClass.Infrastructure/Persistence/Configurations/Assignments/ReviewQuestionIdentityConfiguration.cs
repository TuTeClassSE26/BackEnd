using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Infrastructure.Persistence.Configurations.Assignments;

public sealed class ReviewQuestionIdentityConfiguration : IEntityTypeConfiguration<ReviewQuestionIdentity>
{
    public void Configure(EntityTypeBuilder<ReviewQuestionIdentity> b)
    {
        b.HasKey(x => x.QuestionId);
        b.HasIndex(x => new { x.AssignmentJobId, x.SourceSequence }).IsUnique();
        b.Property(x => x.GenerationHash).HasMaxLength(64).IsRequired();
        b.Property(x => x.ConcurrencyToken).IsConcurrencyToken();
        b.HasOne<ExamImportJob>().WithMany().HasForeignKey(x => x.AssignmentJobId).OnDelete(DeleteBehavior.Restrict);
    }
}
