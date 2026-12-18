using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Subscriptions;

namespace TuteClass.Infrastructure.Persistence.Configurations.Subscriptions;

public sealed class ServicePlanConfiguration : IEntityTypeConfiguration<ServicePlan>
{
    public void Configure(EntityTypeBuilder<ServicePlan> b)
    {
        b.ToTable("ServicePlans", t => t.HasCheckConstraint("CK_ServicePlans_Values", "\"PriceVnd\" >= 0 AND ((\"Code\" = 'Free' AND \"DurationMonths\" = 0 AND NOT \"AllowsAi\" AND \"PriceVnd\" = 0) OR (\"Code\" = 'Monthly' AND \"DurationMonths\" = 1 AND \"AllowsAi\") OR (\"Code\" = 'Yearly' AND \"DurationMonths\" = 12 AND \"AllowsAi\") OR (\"Code\" = 'CreditPack' AND \"DurationMonths\" = 0 AND NOT \"AllowsAi\")) AND (NOT \"IsAvailable\" OR \"Code\" = 'Free' OR \"PriceVnd\" > 0)"));
        b.ToTable(t => t.HasCheckConstraint("CK_ServicePlans_AiCreditQuota", "\"AiCreditQuota\" >= 0"));
        b.HasKey(x => x.ServicePlanId);
        b.Property(x => x.Code).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.HasIndex(x => x.Code).IsUnique();
    }
}
