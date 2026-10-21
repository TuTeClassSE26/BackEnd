using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Tuition;

namespace TuteClass.Infrastructure.Persistence.Configurations.Tuition;

public sealed class TuitionInvoiceSessionConfiguration : IEntityTypeConfiguration<TuitionInvoiceSession>
{
    public void Configure(EntityTypeBuilder<TuitionInvoiceSession> builder)
    {
        builder.ToTable("TuitionInvoiceSessions");
        builder.HasKey(x => new { x.InvoiceId, x.SessionId });
        builder.HasQueryFilter(x => !x.Invoice.IsDeleted);
        builder.Property(x => x.UnitAmount).HasPrecision(12, 2);
        builder.HasOne(x => x.Invoice).WithMany(x => x.Sessions)
            .HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Cascade);
    }
}
