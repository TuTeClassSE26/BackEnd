using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

public sealed partial class AssignmentRepository(ApplicationDbContext context) : IAssignmentRepository
{
    public async Task<AssignmentQuestion?> FindTeacherReferenceQuestionAsync(Guid attachmentId, CancellationToken cancellationToken = default)
    {
        var marker = $"\"attachmentId\":\"{attachmentId:D}\"";
        return await context.AssignmentQuestions.AsNoTracking().FirstOrDefaultAsync(q => !q.IsDeleted
            && q.TeacherReferenceJson != null && q.TeacherReferenceJson.Contains(marker), cancellationToken);
    }
    public async Task<bool> CompareExchangeTeacherReferenceAsync(Guid questionId, string? expected, string value, CancellationToken cancellationToken = default)
        => await context.AssignmentQuestions.Where(q => q.QuestionId == questionId && !q.IsDeleted && !q.Assignment.IsDeleted && q.TeacherReferenceJson == expected)
            .ExecuteUpdateAsync(setters => setters.SetProperty(q => q.TeacherReferenceJson, value), cancellationToken) == 1;
    public async Task<Assignment?> GetAssignmentByRubricIdAsync(Guid rubricId, CancellationToken cancellationToken = default)
    {
        var id = rubricId.ToString().ToLowerInvariant();
        var candidates = await context.Assignments.Include(a => a.Questions).Include(a => a.Class)
            .Where(a => !a.IsDeleted && a.Questions.Any(q => !q.IsDeleted && q.Rubric != null && q.Rubric.ToLower().Contains(id)))
            .ToListAsync(cancellationToken);
        foreach (var assignment in candidates)
        foreach (var question in assignment.Questions.Where(q => !q.IsDeleted && !string.IsNullOrWhiteSpace(q.Rubric)))
        {
            try
            {
                using var json = System.Text.Json.JsonDocument.Parse(question.Rubric!);
                foreach (var property in json.RootElement.EnumerateObject())
                    if (property.Name.Equals("rubricId", StringComparison.OrdinalIgnoreCase)
                        && property.Value.ValueKind == System.Text.Json.JsonValueKind.String
                        && Guid.TryParse(property.Value.GetString(), out var found) && found == rubricId)
                        return assignment;
            }
            catch (System.Text.Json.JsonException) { }
        }
        return null;
    }

    public Task<bool> IsClassScoreVisibleAsync(Guid classId, CancellationToken cancellationToken = default)
        => context.Set<TuteClass.Domain.Entities.Classes.ClassSettings>().AsNoTracking()
            .AnyAsync(settings => settings.ClassId == classId && !settings.Class.IsDeleted && settings.AllowStudentViewGrades, cancellationToken);

    public async Task<AntiCheatPage<TeacherAntiCheatAttemptDto>> GetAntiCheatReportAsync(Guid assignmentId,
        int page = 1, int pageSize = 20, CancellationToken cancellationToken = default)
    {
        var query = context.AssignmentAttempts.AsNoTracking().Where(a => a.AssignmentId == assignmentId);
        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderBy(a => a.Student.User.FullName).ThenBy(a => a.AttemptId)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(a => new TeacherAntiCheatAttemptDto(a.AttemptId, a.StudentId, a.Student.User.FullName,
                a.ViolationCount, a.Status, a.StartedAt, a.SubmittedAt, a.LastViolationAt,
                context.Set<ExamViolation>().Where(v => v.AttemptId == a.AttemptId && v.IsCounted)
                    .GroupBy(v => v.RepresentativeType ?? v.Type)
                    .Select(g => new ViolationTypeCountDto(g.Key, g.Count())).ToList()))
            .ToListAsync(cancellationToken);
        return new(items, total, page, pageSize);
    }

    public async Task<AntiCheatPage<TeacherViolationDto>> GetAttemptViolationsAsync(Guid assignmentId, Guid attemptId,
        int page = 1, int pageSize = 20, CancellationToken cancellationToken = default)
    {
        var query = context.Set<ExamViolation>().AsNoTracking()
            .Where(v => v.AttemptId == attemptId && v.Attempt.AssignmentId == assignmentId && v.IsCounted);
        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(v => v.OccurredAt).ThenBy(v => v.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(v => new TeacherViolationDto(v.Id, v.ResultViolationCount, v.RepresentativeType ?? v.Type, v.OccurredAt,
                context.Set<ExamViolation>().Where(e => e.CountedViolationId == v.Id || e.Id == v.Id)
                    .OrderBy(e => e.OccurredAt).ThenBy(e => e.Id)
                    .Select(e => new ViolationEventDto(e.Id, e.Type, e.OccurredAt, e.ClientOccurredAt)).ToList()))
            .ToListAsync(cancellationToken);
        return new(items, total, page, pageSize);
    }

    public async Task LockAttemptAsync(Guid attemptId, CancellationToken cancellationToken = default)
    {
        if (!context.Database.IsRelational()) return; // Unit-test provider only.
        if (context.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Attempt locking requires a transaction.");
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM \"AssignmentAttempts\" WHERE \"AttemptId\" = {attemptId} FOR UPDATE", cancellationToken);
        // A scoped context may have read this aggregate earlier. Read the committed state
        // after acquiring the lock instead of returning EF's previously tracked instance.
        foreach (var entry in context.ChangeTracker.Entries<ExamViolation>()
                     .Where(e => e.Entity.AttemptId == attemptId).ToList())
            entry.State = EntityState.Detached;
        foreach (var entry in context.ChangeTracker.Entries<StudentAnswer>()
                     .Where(e => e.Entity.AttemptId == attemptId).ToList())
            entry.State = EntityState.Detached;
        foreach (var entry in context.ChangeTracker.Entries<AssignmentAttempt>()
                     .Where(e => e.Entity.AttemptId == attemptId).ToList())
            entry.State = EntityState.Detached;
    }

    public async Task LockAttemptStartAsync(Guid assignmentId, Guid studentId, CancellationToken cancellationToken = default)
    {
        if (!context.Database.IsRelational()) return;
        if (context.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Start locking requires a transaction.");
        // Before an attempt exists, serialize the assignment/student pair across instances.
        var key = $"attempt-start:{assignmentId}:{studentId}";
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken);
    }

    public Task<ExamViolation?> GetViolationReceiptAsync(Guid attemptId, Guid key, CancellationToken cancellationToken = default)
        => context.Set<ExamViolation>().AsNoTracking()
            .SingleOrDefaultAsync(v => v.AttemptId == attemptId && v.IdempotencyKey == key, cancellationToken);

    public Task<ExamViolation?> GetRecentIncidentAsync(Guid attemptId, Guid incidentId, DateTime since, CancellationToken cancellationToken = default)
        => context.Set<ExamViolation>().Where(v => v.AttemptId == attemptId
            && v.IncidentId == incidentId && v.IsCounted && v.OccurredAt > since)
            .OrderByDescending(v => v.OccurredAt).FirstOrDefaultAsync(cancellationToken);

    public async Task AddViolationAsync(ExamViolation violation, CancellationToken cancellationToken = default)
        => await context.Set<ExamViolation>().AddAsync(violation, cancellationToken);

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

    public async Task<Assignment?> FindTeacherDraftOwningQuestionIdsAsync(
        Guid teacherId,
        IReadOnlyCollection<Guid> questionIds,
        CancellationToken cancellationToken = default)
    {
        var ids = questionIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        if (ids.Length == 0)
        {
            return null;
        }

        var owners = await context.AssignmentQuestions
            .AsNoTracking()
            .Where(question => ids.Contains(question.QuestionId))
            .Select(question => new
            {
                question.AssignmentId,
                question.Assignment.Status,
                question.Assignment.CreatedByTeacherId
            })
            .ToListAsync(cancellationToken);

        if (owners.Count == 0)
        {
            return null;
        }

        var assignmentIds = owners.Select(owner => owner.AssignmentId).Distinct().ToArray();
        if (assignmentIds.Length != 1)
        {
            return null;
        }

        var owner = owners[0];
        if (owner.CreatedByTeacherId != teacherId || owner.Status != AssignmentStatuses.Draft)
        {
            return null;
        }

        return await GetAssignmentByIdAsync(
            owner.AssignmentId,
            includeQuestions: true,
            asNoTracking: false,
            cancellationToken);
    }

    public async Task<IReadOnlySet<Guid>> GetTakenQuestionIdsAsync(
        IReadOnlyCollection<Guid> questionIds,
        CancellationToken cancellationToken = default)
    {
        var ids = questionIds.Where(id => id != Guid.Empty).Distinct().ToArray();
        if (ids.Length == 0)
        {
            return new HashSet<Guid>();
        }

        var taken = await context.AssignmentQuestions
            .IgnoreQueryFilters()
            .Where(question => ids.Contains(question.QuestionId))
            .Select(question => question.QuestionId)
            .ToListAsync(cancellationToken);

        return taken.ToHashSet();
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

    public async Task<bool> HaveAllStudentsSubmittedAsync(Guid assignmentId, Guid classId, CancellationToken cancellationToken = default)
    {
        var students = context.ClassStudents.Where(cs => cs.ClassId == classId && !cs.IsDeleted && cs.Status == ClassStudentStatus.Active.ToString());
        return await students.AnyAsync(cancellationToken) && !await students.AnyAsync(cs =>
            !context.AssignmentAttempts.Any(at => at.AssignmentId == assignmentId && at.StudentId == cs.StudentId && !at.IsDeleted &&
                at.SubmittedAt != null && (at.Status == AttemptStatuses.Submitted || at.Status == AttemptStatuses.Graded || at.Status == AttemptStatuses.Expired)), cancellationToken);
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
            .AsNoTracking()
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
                .Include(at => at.StudentAnswers)
                    .ThenInclude(answer => answer.Attachments);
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
        AttachIfDetached(attempt);
        // Saving an answer must advance the parent version even when none of its
        // scalar values changed. The DbContext generates the next token on save.
        context.Entry(attempt).Property(x => x.ConcurrencyToken).IsModified = true;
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
        AttachIfDetached(answer);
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

    public async Task<AttemptAnswerAnnotation?> GetAttemptAnswerAnnotationAsync(
        Guid attemptId,
        Guid questionId,
        Guid attachmentId,
        CancellationToken cancellationToken = default)
    {
        return await context.AttemptAnswerAnnotations
            .FirstOrDefaultAsync(
                item => item.AttemptId == attemptId
                    && item.QuestionId == questionId
                    && item.AttachmentId == attachmentId,
                cancellationToken);
    }

    public async Task AddAttemptAnswerAnnotationAsync(
        AttemptAnswerAnnotation annotation,
        CancellationToken cancellationToken = default)
    {
        await context.AttemptAnswerAnnotations.AddAsync(annotation, cancellationToken);
    }

    public void UpdateAttemptAnswerAnnotation(AttemptAnswerAnnotation annotation)
    {
        context.AttemptAnswerAnnotations.Update(annotation);
    }

    private void AttachIfDetached<TEntity>(TEntity entity) where TEntity : class
    {
        if (context.Entry(entity).State == EntityState.Detached)
        {
            context.Set<TEntity>().Update(entity);
        }
    }
}
