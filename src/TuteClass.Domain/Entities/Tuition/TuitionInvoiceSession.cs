namespace TuteClass.Domain.Entities.Tuition;

// Dependent snapshot: attendance does not determine whether a completed session is billed.
public class TuitionInvoiceSession
{
    public Guid InvoiceId { get; set; }
    public Guid SessionId { get; set; }
    public DateTime StartDateTime { get; set; }
    public decimal UnitAmount { get; set; }
    public TuitionInvoice Invoice { get; set; } = null!;
}
