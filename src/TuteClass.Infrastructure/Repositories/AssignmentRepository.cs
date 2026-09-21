using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

public sealed class AssignmentRepository(ApplicationDbContext context) : IAssignmentRepository
{
    public async Task AddAssignmentAsync(Assignment assignment, CancellationToken cancellationToken = default)
    {
        await context.Assignments.AddAsync(assignment, cancellationToken);
    }

    public async Task<Assignment?> GetAssignmentByIdAsync(
        Guid assignmentId,
        bool includeQuestions = false,
        bool asNoTracking = false,
        CancellationToken cancellationToken = default)
    {
        IQueryable<Assignment> query = context.Assignments;

        if (asNoTracking)
        {
            query = query.AsNoTracking();
        }

        if (includeQuestions)
        {
            query = query
                .Include(a => a.Class)
                    .ThenInclude(c => c.Subject)
                .Include(a => a.Questions.OrderBy(q => q.OrderIndex))
                    .ThenInclude(q => q.Options.OrderBy(o => o.OrderIndex));
        }
        else
        {
            query = query
                .Include(a => a.Class)
                    .ThenInclude(c => c.Subject);
        }

        return await query.FirstOrDefaultAsync(a => a.AssignmentId == assignmentId, cancellationToken);
    }

    public async Task<SessionAssignmentProgressQueryResult> GetPublishedAssignmentProgressBySessionAsync(
        Guid classId,
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        var assignments = await context.Assignments
            .AsNoTracking()
            .Where(a =>
                a.ClassId == classId &&
                a.SessionId == sessionId &&
                a.Status == AssignmentStatuses.Published)
            .OrderByDescending(a => a.CreatedAt)
            .ToListAsync(cancellationToken);

        var totalStudentCount = await context.ClassStudents
            .AsNoTracking()
            .CountAsync(
                classStudent =>
                    classStudent.ClassId == classId &&
                    !classStudent.IsDeleted &&
                    classStudent.Status == ClassStudentStatus.Active.ToString(),
                cancellationToken);

        if (assignments.Count == 0)
        {
            return new SessionAssignmentProgressQueryResult(
                [],
                totalStudentCount,
                new Dictionary<Guid, int>());
        }

        var assignmentIds = assignments.Select(assignment => assignment.AssignmentId).ToList();
        var submittedCountByAssignmentId = await context.AssignmentAttempts
            .AsNoTracking()
            .Where(attempt => assignmentIds.Contains(attempt.AssignmentId))
            .GroupBy(attempt => attempt.AssignmentId)
            .Select(group => new
            {
                AssignmentId = group.Key,
                SubmittedCount = group
                    .Where(attempt =>
                        attempt.Status == AttemptStatuses.Submitted ||
                        attempt.Status == AttemptStatuses.Graded ||
                        attempt.Status == AttemptStatuses.Expired)
                    .Select(attempt => attempt.StudentId)
                    .Distinct()
                    .Count(),
            })
            .ToDictionaryAsync(item => item.AssignmentId, item => item.SubmittedCount, cancellationToken);

        return new SessionAssignmentProgressQueryResult(
            assignments,
            totalStudentCount,
            submittedCountByAssignmentId);
    }

    public async Task<TeacherAssignmentListQueryResult> GetTeacherAssignmentsByClassAsync(
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        var assignments = await context.Assignments
            .AsNoTracking()
            .Include(a => a.Session!)
                .ThenInclude(session => session.Lesson)
            .Where(a => a.ClassId == classId)
            .OrderByDescending(a => a.CreatedAt)
            .ToListAsync(cancellationToken);

        if (assignments.Count == 0)
        {
            var emptyClassStudentCount = await context.ClassStudents
                .AsNoTracking()
                .CountAsync(
                    cs => cs.ClassId == classId &&
                          !cs.IsDeleted &&
                          cs.Status == ClassStudentStatus.Active.ToString(),
                    cancellationToken);

            return new TeacherAssignmentListQueryResult(
                [],
                emptyClassStudentCount,
                new Dictionary<Guid, TeacherAssignmentAttemptStats>(),
                new Dictionary<Guid, Guid>());
        }

        var assignmentIds = assignments.Select(a => a.AssignmentId).ToList();

        var totalStudentCount = await context.ClassStudents
            .AsNoTracking()
            .CountAsync(
                cs => cs.ClassId == classId &&
                      !cs.IsDeleted &&
                      cs.Status == ClassStudentStatus.Active.ToString(),
                cancellationToken);

        var attemptStats = await context.AssignmentAttempts
            .AsNoTracking()
            .Where(at => assignmentIds.Contains(at.AssignmentId))
            .GroupBy(at => at.AssignmentId)
            .Select(group => new
            {
                AssignmentId = group.Key,
                SubmittedCount = group
                    .Where(at => at.Status == AttemptStatuses.Submitted ||
                                 at.Status == AttemptStatuses.Graded ||
                                 at.Status == AttemptStatuses.Expired)
                    .Select(at => at.StudentId)
                    .Distinct()
                    .Count(),
                NeedsGradingCount = group.Count(at => at.Status == AttemptStatuses.Submitted)
            })
            .ToListAsync(cancellationToken);

        var statsByAssignmentId = attemptStats.ToDictionary(
            stat => stat.AssignmentId,
            stat => new TeacherAssignmentAttemptStats(stat.SubmittedCount, stat.NeedsGradingCount));

        var importJobLinks = await context.ExamImportJobs
            .AsNoTracking()
            .Where(j =>
                j.AssignmentId != null &&
                assignmentIds.Contains(j.AssignmentId.Value) &&
                (j.Status == ExamImportStatus.ReviewRequired || j.Status == ExamImportStatus.Verified))
            .Select(j => new { AssignmentId = j.AssignmentId!.Value, j.JobId })
            .ToListAsync(cancellationToken);

        var importJobIdByAssignmentId = importJobLinks
            .GroupBy(link => link.AssignmentId)
            .ToDictionary(group => group.Key, group => group.First().JobId);

        return new TeacherAssignmentListQueryResult(
            assignments,
            totalStudentCount,
            statsByAssignmentId,
            importJobIdByAssignmentId);
    }

    public async Task<IReadOnlyList<Assignment>> GetPublishedExamsForStudentAsync(
        Guid studentId,
        CancellationToken cancellationToken = default)
        => await GetPublishedExamsForStudentCoreAsync(studentId, null, cancellationToken);

    public async Task<IReadOnlyList<Assignment>> GetPublishedExamsForStudentAsync(
        Guid studentId,
        Guid classId,
        CancellationToken cancellationToken = default)
        => await GetPublishedExamsForStudentCoreAsync(studentId, classId, cancellationToken);

    private async Task<IReadOnlyList<Assignment>> GetPublishedExamsForStudentCoreAsync(
        Guid studentId,
        Guid? classId,
        CancellationToken cancellationToken)
    {
        return await context.Assignments
            .AsNoTracking()
            .Include(a => a.Class)
                .ThenInclude(c => c.Subject)
            .Include(a => a.Questions)
            .Include(a => a.Attempts.Where(at => at.StudentId == studentId && !at.IsDeleted))
            .Where(a =>
                a.IsExam &&
                a.Status == AssignmentStatuses.Published &&
                (!classId.HasValue || a.ClassId == classId.Value) &&
                a.Class.ClassStudents.Any(cs => cs.StudentId == studentId && !cs.IsDeleted && cs.Status == ClassStudentStatus.Active.ToString()))
            .OrderByDescending(a => a.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> IsStudentEnrolledInClassAsync(
        Guid classId,
        Guid studentId,
        CancellationToken cancellationToken = default)
    {
        return await context.ClassStudents
            .AsNoTracking()
            .AnyAsync(cs =>
                cs.ClassId == classId &&
                cs.StudentId == studentId &&
                !cs.IsDeleted &&
                cs.Status == ClassStudentStatus.Active.ToString(), cancellationToken);
    }

    public async Task<AssignmentAttempt?> GetAttemptByIdAsync(
        Guid attemptId,
        bool includeDetails = false,
        bool asNoTracking = false,
        CancellationToken cancellationToken = default)
    {
        IQueryable<AssignmentAttempt> query = context.AssignmentAttempts;

        if (asNoTracking)
        {
            query = query.AsNoTracking();
        }

        if (includeDetails)
        {
            query = query
                .Include(at => at.Assignment)
                    .ThenInclude(a => a.Questions.OrderBy(q => q.OrderIndex))
                        .ThenInclude(q => q.Options.OrderBy(o => o.OrderIndex))
                .Include(at => at.Assignment)
                    .ThenInclude(a => a.Class)
                        .ThenInclude(c => c.Subject)
                .Include(at => at.StudentAnswers)
                    .ThenInclude(answer => answer.Attachments);
        }
        else
        {
            query = query
                .Include(at => at.Assignment);
        }

        return await query.FirstOrDefaultAsync(at => at.AttemptId == attemptId, cancellationToken);
    }

    public async Task<AssignmentAttempt?> GetActiveAttemptAsync(
        Guid assignmentId,
        Guid studentId,
        CancellationToken cancellationToken = default)
    {
        return await context.AssignmentAttempts
            .Include(at => at.Assignment)
            .FirstOrDefaultAsync(at =>
                at.AssignmentId == assignmentId &&
                at.StudentId == studentId &&
                at.Status == AttemptStatuses.InProgress, cancellationToken);
    }

    public async Task<IReadOnlyList<AssignmentAttempt>> GetAttemptsByAssignmentAndStudentAsync(
        Guid assignmentId,
        Guid studentId,
        CancellationToken cancellationToken = default)
    {
        return await context.AssignmentAttempts
            .AsNoTracking()
            .Where(at => at.AssignmentId == assignmentId && at.StudentId == studentId)
            .OrderByDescending(at => at.StartedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AssignmentAttempt>> GetAttemptsByAssignmentIdAsync(
        Guid assignmentId,
        bool includeDetails = false,
        CancellationToken cancellationToken = default)
    {
        IQueryable<AssignmentAttempt> query = context.AssignmentAttempts;

        if (includeDetails)
        {
            query = query
                .Include(at => at.Student)
                    .ThenInclude(s => s.User)
                .Include(at => at.StudentAnswers);
        }

        return await query
            .Where(at => at.AssignmentId == assignmentId && !at.IsDeleted)
            .OrderByDescending(at => at.StartedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task AddAttemptAsync(AssignmentAttempt attempt, CancellationToken cancellationToken = default)
    {
        await context.AssignmentAttempts.AddAsync(attempt, cancellationToken);
    }

    public void UpdateAttempt(AssignmentAttempt attempt)
    {
        context.AssignmentAttempts.Update(attempt);
    }

    public async Task<StudentAnswer?> GetStudentAnswerAsync(
        Guid attemptId,
        Guid questionId,
        CancellationToken cancellationToken = default)
    {
        return await context.StudentAnswers
            .Include(sa => sa.Attachments)
            .FirstOrDefaultAsync(sa => sa.AttemptId == attemptId && sa.QuestionId == questionId, cancellationToken);
    }

    public async Task AddStudentAnswerAsync(StudentAnswer answer, CancellationToken cancellationToken = default)
    {
        await context.StudentAnswers.AddAsync(answer, cancellationToken);
    }

    public void UpdateStudentAnswer(StudentAnswer answer)
    {
        context.StudentAnswers.Update(answer);
    }

    public async Task AddStudentAnswerAttachmentAsync(
        StudentAnswerAttachment attachment,
        CancellationToken cancellationToken = default)
    {
        await context.StudentAnswerAttachments.AddAsync(attachment, cancellationToken);
    }

    public async Task<bool> HasAttemptsAsync(
        Guid assignmentId,
        CancellationToken cancellationToken = default)
    {
        return await context.AssignmentAttempts
            .AsNoTracking()
            .AnyAsync(attempt => attempt.AssignmentId == assignmentId, cancellationToken);
    }

    public async Task<Assignment?> GetAssignmentForTeacherGradingAsync(
        Guid assignmentId,
        CancellationToken cancellationToken = default)
    {
        return await context.Assignments
            .AsNoTracking()
            .Include(assignment => assignment.Class)
            .Include(assignment => assignment.Questions.OrderBy(question => question.OrderIndex))
                .ThenInclude(question => question.Options.OrderBy(option => option.OrderIndex))
            .Include(assignment => assignment.Attempts
                .Where(attempt =>
                    attempt.Status == AttemptStatuses.Submitted ||
                    attempt.Status == AttemptStatuses.Graded ||
                    attempt.Status == AttemptStatuses.Expired))
                .ThenInclude(attempt => attempt.Student)
                    .ThenInclude(student => student.User)
            .Include(assignment => assignment.Attempts)
                .ThenInclude(attempt => attempt.StudentAnswers)
                    .ThenInclude(answer => answer.Attachments)
            .Include(assignment => assignment.Attempts)
                .ThenInclude(attempt => attempt.StudentAnswers)
                    .ThenInclude(answer => answer.SelectedOption)
            .FirstOrDefaultAsync(assignment => assignment.AssignmentId == assignmentId, cancellationToken);
    }

    public async Task<AssignmentSubmission?> GetSubmissionByIdAsync(Guid submissionId, CancellationToken cancellationToken = default)
    {
        return await context.AssignmentSubmissions
            .Include(s => s.Student)
                .ThenInclude(st => st.User)
            .Include(s => s.Assignment)
            .FirstOrDefaultAsync(s => s.SubmissionId == submissionId, cancellationToken);
    }

    public async Task<AssignmentSubmission?> GetSubmissionByAssignmentAndStudentAsync(Guid assignmentId, Guid studentId, CancellationToken cancellationToken = default)
    {
        return await context.AssignmentSubmissions
            .Include(s => s.Student)
                .ThenInclude(st => st.User)
            .FirstOrDefaultAsync(s => s.AssignmentId == assignmentId && s.StudentId == studentId, cancellationToken);
    }

    public async Task<IReadOnlyList<AssignmentSubmission>> GetSubmissionsByAssignmentAsync(Guid assignmentId, CancellationToken cancellationToken = default)
    {
        return await context.AssignmentSubmissions
            .Include(s => s.Student)
                .ThenInclude(st => st.User)
            .Where(s => s.AssignmentId == assignmentId)
            .OrderByDescending(s => s.SubmittedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task AddSubmissionAsync(AssignmentSubmission submission, CancellationToken cancellationToken = default)
    {
        await context.AssignmentSubmissions.AddAsync(submission, cancellationToken);
    }

    public void UpdateSubmission(AssignmentSubmission submission)
    {
        context.AssignmentSubmissions.Update(submission);
    }

    public async Task<IReadOnlyList<AssignmentAttempt>> GetAttemptsByAssignmentAsync(Guid assignmentId, bool includeDetails = false, CancellationToken cancellationToken = default)
    {
        IQueryable<AssignmentAttempt> query = context.AssignmentAttempts;

        if (includeDetails)
        {
            query = query
                .Include(a => a.Student)
                    .ThenInclude(st => st.User)
                .Include(a => a.StudentAnswers)
                    .ThenInclude(sa => sa.Question)
                .Include(a => a.Assignment)
                    .ThenInclude(asg => asg.Questions);
        }
        else
        {
            query = query
                .Include(a => a.Student)
                    .ThenInclude(st => st.User);
        }

        return await query
            .Where(a => a.AssignmentId == assignmentId)
            .OrderBy(a => a.StudentId)
            .ToListAsync(cancellationToken);
    }
}
