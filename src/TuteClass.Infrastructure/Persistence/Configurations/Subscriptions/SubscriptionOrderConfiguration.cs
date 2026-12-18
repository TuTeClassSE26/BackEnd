using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Subscriptions;

namespace TuteClass.Infrastructure.Persistence.Configurations.Subscriptions;

public sealed class SubscriptionOrderConfiguration : IEntityTypeConfiguration<SubscriptionOrder>
{
    public void Configure(EntityTypeBuilder<SubscriptionOrder> b)
    {
        b.ToTable("SubscriptionOrders", t => t.HasCheckConstraint("CK_SubscriptionOrders_Values", "\"AmountVnd\" > 0 AND ((\"PlanCode\" = 'CreditPack' AND \"DurationMonths\" = 0) OR (\"PlanCode\" <> 'CreditPack' AND \"DurationMonths\" IN (1, 12)))"));
        b.ToTable(t => t.HasCheckConstraint("CK_SubscriptionOrders_AiCredits", "\"AiCredits\" >= 0"));
        b.HasKey(x => x.SubscriptionOrderId);
        b.Property(x => x.PlanCode).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(24);
        b.Property(x => x.PaymentLinkId).HasMaxLength(100);
        b.Property(x => x.CheckoutUrl).HasMaxLength(2048);
        b.Property(x => x.ReviewReason).HasMaxLength(100);
        b.HasIndex(x => x.OrderCode).IsUnique();
        b.HasIndex(x => x.PaymentLinkId).IsUnique();
        b.HasIndex(x => new { x.TeacherId, x.RequestId }).IsUnique();
        b.HasIndex(x => new { x.Status, x.LastCheckedAt });
        b.HasOne(x => x.Teacher).WithMany().HasForeignKey(x => x.TeacherId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Plan).WithMany().HasForeignKey(x => x.ServicePlanId).OnDelete(DeleteBehavior.Restrict);
    }
}
