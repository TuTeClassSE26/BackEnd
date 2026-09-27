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

    public int ViolationCount { get; set; }
    public string? SubmitReason { get; set; }
    public DateTime? LastViolationAt { get; set; }

    // Keep session lifecycle separate from the existing grading workflow.
    public string SessionStatus => Status == AttemptStatuses.InProgress ? "ACTIVE"
        : SubmitReason is AttemptSubmitReasons.TimeExpired or AttemptSubmitReasons.AntiCheatViolation
            ? "AUTO_SUBMITTED" : "SUBMITTED";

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
            (AttemptStatuses.Graded, AttemptStatuses.Submitted) => true,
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
        if (Status is AttemptStatuses.Graded or AttemptStatuses.Expired)
        {
            throw new InvalidOperationException(
                $"Cannot transition assignment attempt from '{Status}' to '{AttemptStatuses.Graded}'.");
        }

        if (Status == AttemptStatuses.InProgress)
        {
            TransitionTo(AttemptStatuses.Submitted);
        }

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

    /// <summary>
    /// Completes teacher grading without changing <see cref="SubmittedAt"/>.
    /// </summary>
    public void CompleteGrading(decimal score)
    {
        Score = score;
        if (Status == AttemptStatuses.Submitted)
        {
            TransitionTo(AttemptStatuses.Graded);
        }
    }

    /// <summary>
    /// Returns a fully graded attempt to pending teacher grading. Does not change <see cref="SubmittedAt"/>.
    /// </summary>
    public void ReopenGrading()
    {
        if (Status == AttemptStatuses.Graded)
        {
            TransitionTo(AttemptStatuses.Submitted);
        }

        Score = null;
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
