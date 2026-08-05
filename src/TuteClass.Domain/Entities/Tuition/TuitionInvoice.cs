using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Tuition;

public class TuitionInvoice : SoftDeletableEntity
{
    public Guid InvoiceId { get; set; } = Guid.NewGuid();

    public Guid ClassId { get; set; }

    public Guid StudentId { get; set; }

    public int Month { get; set; }

    public int Year { get; set; }

    public decimal Amount { get; set; }

    public string Status { get; set; } = string.Empty;

    public DateTime DueDate { get; set; }

    public ClassEntity Class { get; set; } = null!;

    public StudentProfile Student { get; set; } = null!;

    public ICollection<TuitionPayment> TuitionPayments { get; set; } = [];
}
