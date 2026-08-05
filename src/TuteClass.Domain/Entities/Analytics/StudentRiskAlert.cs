using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Analytics;

public class StudentRiskAlert : SoftDeletableEntity
{
    public Guid AlertId { get; set; } = Guid.NewGuid();

    public Guid StudentId { get; set; }

    public Guid ClassId { get; set; }

    public string AlertType { get; set; } = string.Empty;

    public string Reason { get; set; } = string.Empty;

    public string RiskLevel { get; set; } = string.Empty;

    public bool IsResolved { get; set; }

    public DateTime? ResolvedAt { get; set; }

    public Guid? ResolvedByUserId { get; set; }

    public StudentProfile Student { get; set; } = null!;

    public ClassEntity Class { get; set; } = null!;
}
