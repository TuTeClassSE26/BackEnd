using TuteClass.Domain.Enums;
namespace TuteClass.Domain.Entities.Assignments;

// Review identity exists independently of AssignmentQuestion (which is created at publish).
public sealed class ReviewQuestionIdentity
{
    public Guid QuestionId { get; set; }
    public Guid AssignmentJobId { get; set; }
    public int SourceSequence { get; set; }
    public string GenerationHash { get; set; } = string.Empty;
    public int CurrentVersion { get; set; } = 1;
    public int NextVisualVersion { get; set; } = 1;
    public Guid VisualId { get; set; } = Guid.NewGuid();
    public Guid? ApprovedOperationId { get; set; }
    public Guid ConcurrencyToken { get; set; } = Guid.NewGuid();
}

public sealed class ReviewQuestionRevision
{
    public Guid QuestionId { get; set; }
    public int QuestionVersion { get; set; }
    public string RawQuestionJson { get; set; } = string.Empty;
    public string SnapshotJson { get; set; } = string.Empty;
    public string SnapshotHash { get; set; } = string.Empty;
    public string HashProfile { get; set; } = string.Empty;
    public string SnapshotRefJson { get; set; } = string.Empty;
    public string VerificationStatus { get; set; } = string.Empty;
    public Guid? EditedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class VisualOperation
{
    public Guid OperationId { get; set; }
    public Guid VisualJobId { get; set; }
    public Guid AssignmentJobId { get; set; }
    public int SourceSequence { get; set; }
    public Guid QuestionId { get; set; }
    public int QuestionVersion { get; set; }
    public string SnapshotHash { get; set; } = string.Empty;
    public string HashProfile { get; set; } = string.Empty;
    public Guid VisualId { get; set; }
    public int VisualVersion { get; set; }
    public string IdempotencyKey { get; set; } = string.Empty;
    public string RequestHash { get; set; } = string.Empty;
    public string Policy { get; set; } = "auto";
    public string ConfigurationJson { get; set; } = string.Empty;
    public DateTime? CancelledAt { get; set; }
    public string Status { get; set; } = StemVisualStatus.Pending;
    public string? Necessity { get; set; }
    public DateTime DeadlineAt { get; set; }
    public string? TerminalHash { get; set; }
    public string? TerminalJson { get; set; }
    public Guid ConcurrencyToken { get; set; } = Guid.NewGuid();
}

public sealed class VisualCandidate
{
    public Guid OperationId { get; set; }
    public string ManifestJson { get; set; } = string.Empty;
    public string ManifestRefJson { get; set; } = string.Empty;
    public string OutputRefJson { get; set; } = string.Empty;
    public string Status { get; set; } = StemVisualStatus.ReviewRequired;
    public Guid? ApprovedByUserId { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public Guid? RemovedByUserId { get; set; }
    public DateTime? RemovedAt { get; set; }
    public Guid? RejectedByUserId { get; set; }
    public DateTime? RejectedAt { get; set; }
}
