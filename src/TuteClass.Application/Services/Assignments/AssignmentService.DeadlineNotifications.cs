using Microsoft.Extensions.Logging;
using TuteClass.Application.Services.Notifications.Outbox;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments;

public sealed partial class AssignmentService
{
    internal static readonly TimeSpan DueSoonWindow = TimeSpan.FromDays(3);
    internal static readonly TimeSpan DeadlinePassedLookback = TimeSpan.FromDays(7);

    public async Task ProcessDeadlineNotificationsAsync(CancellationToken cancellationToken = default)
    {
        var utcNow = DateTime.UtcNow;

        var dueSoon = await assignmentRepository.GetPublishedAssignmentsWithDeadlineBetweenAsync(
            utcNow,
            utcNow.Add(DueSoonWindow),
            cancellationToken);
        foreach (var assignment in dueSoon)
        {
            try
            {
                var studentUserIds = await assignmentRepository.GetActiveStudentUserIdsWithoutSubmissionAsync(
                    assignment.AssignmentId,
                    assignment.ClassId,
                    cancellationToken);
                await notificationOutboxWriter.EnqueueAsync(
                    NotificationEvents.AssignmentDueSoon(
                        assignment.AssignmentId,
                        assignment.ClassId,
                        assignment.ClassName,
                        assignment.Title,
                        assignment.Deadline,
                        studentUserIds),
                    cancellationToken);
                await unitOfWork.SaveChangesAsync(cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                unitOfWork.ClearTrackedChanges();
                logger.LogError(exception,
                    "Due-soon notification failed. AssignmentId={AssignmentId}", assignment.AssignmentId);
            }
        }

        var passed = await assignmentRepository.GetPublishedAssignmentsWithDeadlineBetweenAsync(
            utcNow.Subtract(DeadlinePassedLookback),
            utcNow,
            cancellationToken);
        foreach (var assignment in passed)
        {
            try
            {
                await FinalizeExpiredAttemptsAsync(assignment.AssignmentId, cancellationToken);

                var teacherUserId = await classRepository.GetTeacherUserIdForClassAsync(assignment.ClassId, cancellationToken);
                if (teacherUserId is Guid resolvedTeacherUserId)
                {
                    var counts = await assignmentRepository.GetSubmissionCountsAsync(
                        assignment.AssignmentId,
                        assignment.ClassId,
                        cancellationToken);
                    await notificationOutboxWriter.EnqueueAsync(
                        NotificationEvents.AssignmentDeadlinePassed(
                            assignment.AssignmentId,
                            assignment.ClassId,
                            assignment.ClassName,
                            assignment.Title,
                            assignment.Deadline,
                            counts.SubmittedCount,
                            counts.StudentCount,
                            resolvedTeacherUserId),
                        cancellationToken);
                    await unitOfWork.SaveChangesAsync(cancellationToken);
                }

                await TryNotifyGradingCompletedAsync(assignment.AssignmentId, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                unitOfWork.ClearTrackedChanges();
                logger.LogError(exception,
                    "Deadline notification processing failed. AssignmentId={AssignmentId}", assignment.AssignmentId);
            }
        }
    }

    /// <summary>
    /// Notifies each student with a graded attempt once the whole assignment is graded and scores are viewable.
    /// </summary>
    public async Task TryNotifyGradingCompletedAsync(Guid assignmentId, CancellationToken cancellationToken = default)
    {
        var assignment = await assignmentRepository.GetAssignmentByIdAsync(
            assignmentId,
            includeQuestions: false,
            asNoTracking: true,
            cancellationToken);
        if (assignment is null || assignment.IsDeleted || assignment.Status != AssignmentStatuses.Published)
        {
            return;
        }

        if (!await AreScoresReleasableAsync(assignment, cancellationToken) ||
            await assignmentRepository.HasAttemptsAwaitingGradingAsync(assignmentId, cancellationToken) ||
            !await assignmentRepository.IsClassScoreVisibleAsync(assignment.ClassId, cancellationToken))
        {
            return;
        }

        var recipients = await assignmentRepository.GetGradedAttemptRecipientsAsync(
            assignmentId,
            assignment.ClassId,
            cancellationToken);
        if (recipients.Count == 0)
        {
            return;
        }

        var classEntity = await classRepository.GetByIdAsync(assignment.ClassId, cancellationToken);
        var className = classEntity?.ClassName ?? "lớp học";
        foreach (var recipient in recipients)
        {
            await notificationOutboxWriter.EnqueueAsync(
                NotificationEvents.AssignmentGraded(
                    recipient.AttemptId,
                    assignment.ClassId,
                    className,
                    assignment.Title,
                    recipient.StudentUserId),
                cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private async Task NotifyGradingCompletedSafelyAsync(Guid assignmentId, CancellationToken cancellationToken)
    {
        try
        {
            await TryNotifyGradingCompletedAsync(assignmentId, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            unitOfWork.ClearTrackedChanges();
            logger.LogError(exception,
                "Grading-completed notification failed. AssignmentId={AssignmentId}", assignmentId);
        }
    }

    private async Task<bool> AreScoresReleasableAsync(
        TuteClass.Domain.Entities.Assignments.Assignment assignment,
        CancellationToken cancellationToken)
        => assignment.Deadline is { } deadline && deadline <= DateTime.UtcNow
           || await assignmentRepository.HaveAllStudentsSubmittedAsync(assignment.AssignmentId, assignment.ClassId, cancellationToken);

    private async Task FinalizeExpiredAttemptsAsync(Guid assignmentId, CancellationToken cancellationToken)
    {
        var attemptIds = await assignmentRepository.GetInProgressAttemptIdsAsync(assignmentId, cancellationToken);
        foreach (var attemptId in attemptIds)
        {
            try
            {
                await InAttemptTransactionAsync(async () =>
                {
                    await assignmentRepository.LockAttemptAsync(attemptId, cancellationToken);
                    var attempt = await assignmentRepository.GetAttemptByIdAsync(
                        attemptId,
                        includeDetails: true,
                        asNoTracking: false,
                        cancellationToken);
                    if (attempt is null || attempt.IsDeleted || attempt.Status != AttemptStatuses.InProgress)
                    {
                        return false;
                    }

                    var expiresAt = ResolveExpiresAt(attempt, attempt.Assignment);
                    if (DateTime.UtcNow <= expiresAt)
                    {
                        return false;
                    }

                    await FinalizeTimedOutAttemptAsync(attempt, expiresAt, cancellationToken);
                    return true;
                }, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception,
                    "Finalizing expired attempt failed. AttemptId={AttemptId}, AssignmentId={AssignmentId}",
                    attemptId,
                    assignmentId);
            }
        }
    }
}
