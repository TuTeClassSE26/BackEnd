using Microsoft.EntityFrameworkCore;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.Infrastructure.Repositories;

public sealed partial class AssignmentRepository
{
    public async Task<IReadOnlyList<AssignmentDeadlineCandidate>> GetPublishedAssignmentsWithDeadlineBetweenAsync(
        DateTime fromExclusive,
        DateTime toInclusive,
        CancellationToken cancellationToken = default)
        => await context.Assignments
            .AsNoTracking()
            .Where(a => !a.IsDeleted &&
                        !a.Class.IsDeleted &&
                        a.Status == AssignmentStatuses.Published &&
                        a.Deadline != null &&
                        a.Deadline > fromExclusive &&
                        a.Deadline <= toInclusive)
            .OrderBy(a => a.Deadline)
            .Select(a => new AssignmentDeadlineCandidate(a.AssignmentId, a.ClassId, a.Class.ClassName, a.Title, a.Deadline!.Value))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> GetActiveStudentUserIdsWithoutSubmissionAsync(
        Guid assignmentId,
        Guid classId,
        CancellationToken cancellationToken = default)
        => await ActiveClassStudents(classId)
            .Where(cs => !context.AssignmentAttempts.Any(at =>
                at.AssignmentId == assignmentId &&
                at.StudentId == cs.StudentId &&
                !at.IsDeleted &&
                at.SubmittedAt != null &&
                (at.Status == AttemptStatuses.Submitted || at.Status == AttemptStatuses.Graded || at.Status == AttemptStatuses.Expired)))
            .Select(cs => cs.Student.UserId)
            .ToListAsync(cancellationToken);

    public async Task<AssignmentSubmissionCounts> GetSubmissionCountsAsync(
        Guid assignmentId,
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        var students = ActiveClassStudents(classId);
        var total = await students.CountAsync(cancellationToken);
        var submitted = await students.CountAsync(cs => context.AssignmentAttempts.Any(at =>
            at.AssignmentId == assignmentId &&
            at.StudentId == cs.StudentId &&
            !at.IsDeleted &&
            at.SubmittedAt != null &&
            (at.Status == AttemptStatuses.Submitted || at.Status == AttemptStatuses.Graded || at.Status == AttemptStatuses.Expired)),
            cancellationToken);
        return new AssignmentSubmissionCounts(submitted, total);
    }

    public async Task<IReadOnlyList<Guid>> GetInProgressAttemptIdsAsync(
        Guid assignmentId,
        CancellationToken cancellationToken = default)
        => await context.AssignmentAttempts
            .AsNoTracking()
            .Where(at => at.AssignmentId == assignmentId && !at.IsDeleted && at.Status == AttemptStatuses.InProgress)
            .Select(at => at.AttemptId)
            .ToListAsync(cancellationToken);

    public Task<bool> HasAttemptsAwaitingGradingAsync(
        Guid assignmentId,
        CancellationToken cancellationToken = default)
        => context.AssignmentAttempts
            .AsNoTracking()
            .AnyAsync(at => at.AssignmentId == assignmentId &&
                            !at.IsDeleted &&
                            (at.Status == AttemptStatuses.Submitted || at.Status == AttemptStatuses.InProgress),
                cancellationToken);

    public async Task<IReadOnlyList<GradedAttemptRecipient>> GetGradedAttemptRecipientsAsync(
        Guid assignmentId,
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        var activeStudentIds = ActiveClassStudents(classId).Select(cs => cs.StudentId);
        var attempts = await context.AssignmentAttempts
            .AsNoTracking()
            .Where(at => at.AssignmentId == assignmentId &&
                         !at.IsDeleted &&
                         at.Status == AttemptStatuses.Graded &&
                         at.GradesPublishedAt != null &&
                         activeStudentIds.Contains(at.StudentId))
            .Select(at => new { at.AttemptId, at.StudentId, at.Student.UserId, at.SubmittedAt, at.StartedAt })
            .ToListAsync(cancellationToken);

        return attempts
            .GroupBy(at => at.StudentId)
            .Select(group => group.OrderByDescending(at => at.SubmittedAt ?? at.StartedAt).First())
            .Select(at => new GradedAttemptRecipient(at.AttemptId, at.UserId))
            .ToList();
    }

    private IQueryable<TuteClass.Domain.Entities.Classes.ClassStudent> ActiveClassStudents(Guid classId)
        => context.ClassStudents
            .AsNoTracking()
            .Where(cs => cs.ClassId == classId && !cs.IsDeleted && cs.Status == ClassStudentStatus.Active.ToString());
}
