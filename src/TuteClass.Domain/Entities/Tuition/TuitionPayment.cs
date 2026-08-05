using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Tuition;

public class TuitionPayment : SoftDeletableEntity
{
    public Guid PaymentId { get; set; } = Guid.NewGuid();

    public Guid InvoiceId { get; set; }

    public decimal Amount { get; set; }

    public string PaymentMethod { get; set; } = string.Empty;

    public DateTime PaidAt { get; set; }

    public string? Note { get; set; }

    public TuitionInvoice Invoice { get; set; } = null!;
}
