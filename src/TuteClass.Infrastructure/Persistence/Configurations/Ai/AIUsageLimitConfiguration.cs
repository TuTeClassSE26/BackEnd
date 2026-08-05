using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Ai;

namespace TuteClass.Infrastructure.Persistence.Configurations.Ai;

public class AIUsageLimitConfiguration : IEntityTypeConfiguration<AIUsageLimit>
{
    public void Configure(EntityTypeBuilder<AIUsageLimit> builder)
    {
        builder.ToTable("AIUsageLimits");

        builder.HasKey(l => l.LimitId);

        builder.HasIndex(l => new { l.UserId, l.Month, l.Year })
            .IsUnique()
            .HasDatabaseName("UX_AIUsageLimits_UserId_Month_Year")
            .HasFilter("\"IsDeleted\" = false");
    }
}
