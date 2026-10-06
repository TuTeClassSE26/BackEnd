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
        builder.Property(p => p.Status).HasMaxLength(30).IsRequired();
        builder.Property(p => p.BankBin).HasMaxLength(6);
        builder.Property(p => p.BankAccountNumber).HasMaxLength(50);
        builder.Property(p => p.BankAccountHolderName).HasMaxLength(255);
        builder.Property(p => p.TransferContent).HasMaxLength(25);
        builder.HasIndex(p => p.InvoiceId).IsUnique()
            .HasFilter("\"IsDeleted\" = false AND \"Status\" IN ('Pending', 'Confirmed')");
    }
}
