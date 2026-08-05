using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Tuition;

namespace TuteClass.Infrastructure.Persistence.Configurations.Tuition;

public class TuitionPaymentConfiguration : IEntityTypeConfiguration<TuitionPayment>
{
    public void Configure(EntityTypeBuilder<TuitionPayment> builder)
    {
        builder.ToTable("TuitionPayments");

        builder.HasKey(p => p.PaymentId);

        builder.Property(p => p.Amount).HasPrecision(12, 2);
        builder.Property(p => p.PaymentMethod).HasMaxLength(50).IsRequired();
        builder.Property(p => p.Note);
    }
}
