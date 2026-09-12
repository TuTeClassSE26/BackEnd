namespace TuteClass.Domain.Entities.Assignments;

/// <summary>Immutable event/receipt fields; a counted root's representative type may be refined within its incident window.</summary>
public sealed class ExamViolation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AttemptId { get; set; }
    public string Type { get; set; } = string.Empty;
    public Guid IncidentId { get; set; }
    public DateTime OccurredAt { get; set; }
    public DateTime? ClientOccurredAt { get; set; }
    public string? Metadata { get; set; }
    public Guid IdempotencyKey { get; set; }

    public Guid? CountedViolationId { get; set; }
    public string? RepresentativeType { get; set; }
    public bool IsCounted { get; set; }
    // Frozen logical response: replay must not drift after a later submit or violation.
    public int ResultViolationCount { get; set; }
    public string ResultAction { get; set; } = string.Empty;
    public string ResultSessionStatus { get; set; } = string.Empty;
    public string? ResultSubmitReason { get; set; }
    public AssignmentAttempt Attempt { get; set; } = null!;
}
