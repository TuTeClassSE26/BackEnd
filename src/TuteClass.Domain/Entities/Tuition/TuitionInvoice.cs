using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Tuition;

public class TuitionInvoice : SoftDeletableEntity
{
    public Guid InvoiceId { get; set; } = Guid.NewGuid();

    public Guid ClassId { get; set; }

    public Guid StudentId { get; set; }

    public int Month { get; set; }

    public int Year { get; set; }

    public int PeriodMonths { get; set; } = 1;

    public DateTime PeriodStart { get; set; }

    public DateTime PeriodEnd { get; set; }

    public int PeriodNumber { get; set; } = 1;

    public int CycleSessions { get; set; }

    public string FeeType { get; set; } = string.Empty;

    public decimal UnitAmount { get; set; }

    public int Units { get; set; }

    public decimal Amount { get; set; }

    public decimal? AdjustedAmount { get; set; }

    public string Status { get; set; } = string.Empty;

    public DateTime DueDate { get; set; }

    public DateTime? ReviewDeadline { get; set; }

    public DateTime? PublishedAt { get; set; }

    public ICollection<TuitionInvoiceSession> Sessions { get; set; } = [];

    public ClassEntity Class { get; set; } = null!;

    public StudentProfile Student { get; set; } = null!;

    public ICollection<TuitionPayment> TuitionPayments { get; set; } = [];
}
