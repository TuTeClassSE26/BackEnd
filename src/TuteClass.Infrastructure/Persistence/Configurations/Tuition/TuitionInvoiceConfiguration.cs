using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Tuition;

namespace TuteClass.Infrastructure.Persistence.Configurations.Tuition;

public class TuitionInvoiceConfiguration : IEntityTypeConfiguration<TuitionInvoice>
{
    public void Configure(EntityTypeBuilder<TuitionInvoice> builder)
    {
        builder.ToTable("TuitionInvoices");

        builder.HasKey(i => i.InvoiceId);

        builder.Property(i => i.Amount).HasPrecision(12, 2);
        builder.Property(i => i.Status).HasMaxLength(30).IsRequired();

        builder.HasIndex(i => new { i.ClassId, i.StudentId, i.Month, i.Year })
            .IsUnique()
            .HasDatabaseName("UX_TuitionInvoices_ClassId_StudentId_Month_Year")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasMany(i => i.TuitionPayments)
            .WithOne(p => p.Invoice)
            .HasForeignKey(p => p.InvoiceId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
