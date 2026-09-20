using TuteClass.Domain.Common;

using TuteClass.Domain.Enums;

namespace TuteClass.Domain.Entities.Assignments;

public class AssignmentAttempt : SoftDeletableEntity
{
    public Guid AttemptId { get; set; } = Guid.NewGuid();

    public Guid AssignmentId { get; set; }

    public Guid StudentId { get; set; }

    public DateTime StartedAt { get; set; }

    /// <summary>
    /// Server-authoritative deadline captured when the attempt starts. It must not
    /// move when assignment settings are edited later.
    /// </summary>
    public DateTime? ExpiresAt { get; set; }

    public DateTime? SubmittedAt { get; set; }

    public decimal? Score { get; set; }

    public string? TeacherFeedback { get; set; }

    public string Status { get; set; } = string.Empty;

    /// <summary>
    /// Provider-neutral optimistic concurrency token used to serialize answer,
    /// expiration, and submission state changes.
    /// </summary>
    public Guid ConcurrencyToken { get; set; } = Guid.NewGuid();

    public Assignment Assignment { get; set; } = null!;

    public StudentProfile Student { get; set; } = null!;

    public ICollection<StudentAnswer> StudentAnswers { get; set; } = [];

    public bool CanTransitionTo(string targetStatus)
    {
        if (string.Equals(Status, targetStatus, StringComparison.Ordinal))
        {
            return true;
        }

        return (Status, targetStatus) switch
        {
            (AttemptStatuses.InProgress, AttemptStatuses.Submitted) => true,
            (AttemptStatuses.InProgress, AttemptStatuses.Expired) => true,
            (AttemptStatuses.Submitted, AttemptStatuses.Graded) => true,
            _ => false
        };
    }

    public void MarkAsSubmitted(DateTime submittedAt)
    {
        TransitionTo(AttemptStatuses.Submitted);
        SubmittedAt = submittedAt;
        Score = null;
    }

    public void MarkAsGraded(decimal score, DateTime submittedAt)
    {
        TransitionTo(AttemptStatuses.Submitted);
        Score = score;
        SubmittedAt = submittedAt;
        TransitionTo(AttemptStatuses.Graded);
    }

    public void MarkAsExpired(decimal score, DateTime expiresAt)
    {
        TransitionTo(AttemptStatuses.Expired);
        Score = score;
        SubmittedAt = expiresAt;
    }

    private void TransitionTo(string targetStatus)
    {
        if (!CanTransitionTo(targetStatus))
        {
            throw new InvalidOperationException(
                $"Cannot transition assignment attempt from '{Status}' to '{targetStatus}'.");
        }

        Status = targetStatus;
    }
}
