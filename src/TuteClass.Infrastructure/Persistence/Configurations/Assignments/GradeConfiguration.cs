using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Infrastructure.Persistence.Configurations.Assignments;

public class GradeConfiguration : IEntityTypeConfiguration<Grade>
{
    public void Configure(EntityTypeBuilder<Grade> builder)
    {
        builder.ToTable("Grades");

        builder.HasKey(g => g.GradeId);

        builder.Property(g => g.Score).HasPrecision(5, 2);
        builder.Property(g => g.MaxScore).HasPrecision(5, 2);
        builder.Property(g => g.Feedback);

        builder.HasIndex(g => g.SubmissionId)
            .IsUnique()
            .HasDatabaseName("UX_Grades_SubmissionId")
            .HasFilter("\"IsDeleted\" = false");
    }
}
