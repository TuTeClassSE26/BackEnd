using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Subscriptions;

namespace TuteClass.Infrastructure.Persistence.Configurations.Subscriptions;

public sealed class SubscriptionPaymentConfiguration : IEntityTypeConfiguration<SubscriptionPayment>
{
    public void Configure(EntityTypeBuilder<SubscriptionPayment> b)
    {
        b.ToTable("SubscriptionPayments");
        b.HasKey(x => x.SubscriptionPaymentId);
        b.Property(x => x.Reference).HasMaxLength(150).IsRequired();
        b.Property(x => x.Currency).HasMaxLength(10).IsRequired();
        b.HasIndex(x => x.Reference).IsUnique();
        b.HasOne(x => x.Order).WithMany(x => x.Payments).HasForeignKey(x => x.SubscriptionOrderId).OnDelete(DeleteBehavior.Restrict);
    }
}
