using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Ai;

namespace TuteClass.Infrastructure.Persistence.Configurations.Ai;

public class AIRequestConfiguration : IEntityTypeConfiguration<AIRequest>
{
    public void Configure(EntityTypeBuilder<AIRequest> builder)
    {
        builder.ToTable("AIRequests");

        builder.HasKey(r => r.AIRequestId);

        builder.Property(r => r.FeatureType).HasMaxLength(50).IsRequired();
        builder.Property(r => r.Prompt).IsRequired();
        builder.Property(r => r.Response);
        builder.Property(r => r.Cost).HasPrecision(10, 4);

        builder.HasIndex(r => new { r.UserId, r.CreatedAt })
            .HasDatabaseName("IX_AIRequests_UserId_CreatedAt");
    }
}
