namespace TuteClass.Application.Services.Assignments.Models;

public sealed record AssignmentDeadlineCandidate(
    Guid AssignmentId,
    Guid ClassId,
    string ClassName,
    string Title,
    DateTime Deadline);

public sealed record AssignmentSubmissionCounts(int SubmittedCount, int StudentCount);

public sealed record GradedAttemptRecipient(Guid AttemptId, Guid StudentUserId);
