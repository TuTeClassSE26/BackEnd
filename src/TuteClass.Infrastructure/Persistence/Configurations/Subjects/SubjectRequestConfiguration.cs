using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Subjects;

namespace TuteClass.Infrastructure.Persistence.Configurations.Subjects;

public class SubjectRequestConfiguration : IEntityTypeConfiguration<SubjectRequest>
{
    public void Configure(EntityTypeBuilder<SubjectRequest> builder)
    {
        builder.ToTable("SubjectRequests");

        builder.HasKey(r => r.SubjectRequestId);

        builder.Property(r => r.SubjectName).HasMaxLength(255).IsRequired();
        builder.Property(r => r.NormalizedName).HasMaxLength(255).IsRequired();
        builder.Property(r => r.Description);
        builder.Property(r => r.Status).HasMaxLength(30).IsRequired();
        builder.Property(r => r.ReviewNote);

        builder.HasIndex(r => r.Status)
            .HasDatabaseName("IX_SubjectRequests_Status")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(r => new { r.RequestedByTeacherId, r.NormalizedName })
            .IsUnique()
            .HasDatabaseName("UX_SubjectRequests_Teacher_NormalizedName_Pending")
            .HasFilter("\"Status\" = 'Pending' AND \"IsDeleted\" = false");
    }
}
