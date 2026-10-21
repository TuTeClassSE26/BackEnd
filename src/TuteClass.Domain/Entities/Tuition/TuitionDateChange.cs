namespace TuteClass.Domain.Entities.Tuition;

public class TuitionDateChange
{
    public Guid ChangeId { get; set; } = Guid.NewGuid();
    public Guid ClassId { get; set; }
    public Guid StudentId { get; set; }
    public Guid ChangedByUserId { get; set; }
    public DateTime ChangedAt { get; set; }
    public string Reason { get; set; } = string.Empty;
    public DateOnly PreviousStartDate { get; set; }
    public DateOnly? PreviousEndDate { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public string InvoiceChangesJson { get; set; } = "[]";
}
