using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Entities.Analytics;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Curriculum;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

/// <summary>
/// EF implementation for IAnalyticsRepository. Put Include/query logic only here.
/// </summary>
public sealed class AnalyticsRepository(ApplicationDbContext context) : IAnalyticsRepository
{
    public async Task<IReadOnlyList<AssignmentAttempt>> GetGradedAttemptsForStudentClassAsync(
        Guid studentId,
        Guid classId,
        DateTime? fromUtc,
        DateTime? toUtcExclusive,
        CancellationToken cancellationToken = default)
    {
        var query = context.AssignmentAttempts
            .AsNoTracking()
            .Include(a => a.Assignment)
                .ThenInclude(assignment => assignment.Class)
            .Include(a => a.Assignment)
                .ThenInclude(assignment => assignment.Questions)
                    .ThenInclude(q => q.CurriculumNode)
            .Include(a => a.StudentAnswers)
                .ThenInclude(answer => answer.Attachments)
            .Where(a =>
                a.StudentId == studentId
                && (a.Status == AttemptStatuses.Graded || a.Status == AttemptStatuses.Expired)
                && a.SubmittedAt != null
                && a.Assignment.ClassId == classId);

        if (fromUtc.HasValue)
        {
            query = query.Where(a => a.SubmittedAt >= fromUtc.Value);
        }

        if (toUtcExclusive.HasValue)
        {
            query = query.Where(a => a.SubmittedAt < toUtcExclusive.Value);
        }

        return await query
            .OrderBy(a => a.SubmittedAt)
            .ThenBy(a => a.AssignmentId)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<AssignmentAttempt>>> GetGradedAttemptsForClassStudentsAsync(
        Guid classId,
        IReadOnlyCollection<Guid> studentIds,
        CancellationToken cancellationToken = default)
    {
        if (studentIds.Count == 0)
        {
            return new Dictionary<Guid, IReadOnlyList<AssignmentAttempt>>();
        }

        var ids = studentIds.Distinct().ToList();
        var attempts = await context.AssignmentAttempts
            .AsNoTracking()
            .Include(a => a.Assignment)
                .ThenInclude(assignment => assignment.Questions)
            .Include(a => a.StudentAnswers)
            .Where(a =>
                ids.Contains(a.StudentId)
                && (a.Status == AttemptStatuses.Graded || a.Status == AttemptStatuses.Expired)
                && a.SubmittedAt != null
                && a.Assignment.ClassId == classId
                && a.Assignment.IsExam
                && a.GradesPublishedAt != null)
            .OrderBy(a => a.SubmittedAt)
            .ToListAsync(cancellationToken);

        // Same rule as the student's own dashboard: only released scores, and one (the latest) attempt per assignment.
        return attempts
            .GroupBy(a => a.StudentId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<AssignmentAttempt>)g
                    .GroupBy(a => a.AssignmentId)
                    .Select(byAssignment => byAssignment.OrderByDescending(a => a.StartedAt).First())
                    .OrderBy(a => a.SubmittedAt)
                    .ToList());
    }

    public async Task<IReadOnlyDictionary<Guid, CurriculumNode>> GetCurriculumNodesByIdsAsync(
        IReadOnlyCollection<Guid> nodeIds,
        CancellationToken cancellationToken = default)
    {
        if (nodeIds.Count == 0)
        {
            return new Dictionary<Guid, CurriculumNode>();
        }

        var ids = nodeIds.Distinct().ToList();
        var nodes = await context.CurriculumNodes
            .AsNoTracking()
            .Where(n => ids.Contains(n.CurriculumNodeId))
            .ToListAsync(cancellationToken);

        // Walk parents so chapter/lesson names resolve for knowledge nodes.
        var parentIds = nodes
            .Where(n => n.ParentId.HasValue && !ids.Contains(n.ParentId.Value))
            .Select(n => n.ParentId!.Value)
            .Distinct()
            .ToList();
        while (parentIds.Count > 0)
        {
            var parents = await context.CurriculumNodes
                .AsNoTracking()
                .Where(n => parentIds.Contains(n.CurriculumNodeId))
                .ToListAsync(cancellationToken);
            nodes.AddRange(parents);
            ids.AddRange(parents.Select(p => p.CurriculumNodeId));
            parentIds = parents
                .Where(n => n.ParentId.HasValue && !ids.Contains(n.ParentId.Value))
                .Select(n => n.ParentId!.Value)
                .Distinct()
                .ToList();
        }

        return nodes.ToDictionary(n => n.CurriculumNodeId);
    }

    public Task<StudentAssessmentComment?> GetAssessmentCommentAsync(
        Guid studentId,
        Guid subjectId,
        CancellationToken cancellationToken = default) =>
        context.StudentAssessmentComments
            .FirstOrDefaultAsync(
                c => c.StudentId == studentId && c.SubjectId == subjectId,
                cancellationToken);

    public async Task AddAssessmentCommentAsync(
        StudentAssessmentComment comment,
        CancellationToken cancellationToken = default) =>
        await context.StudentAssessmentComments.AddAsync(comment, cancellationToken);

    public void UpdateAssessmentComment(StudentAssessmentComment comment) =>
        context.StudentAssessmentComments.Update(comment);

    public Task<StudentAssessmentInsightCache?> GetInsightCacheAsync(
        Guid studentId,
        Guid classId,
        Guid subjectId,
        DateTime? fromUtc,
        DateTime? toUtcExclusive,
        string timezone,
        string visibilityPolicy,
        string insightScope,
        string? targetId,
        string dataFingerprint,
        string generationConfigVersion,
        CancellationToken cancellationToken = default) =>
        context.StudentAssessmentInsightCaches
            .FirstOrDefaultAsync(
                c => c.StudentId == studentId
                     && c.ClassId == classId
                     && c.SubjectId == subjectId
                     && c.FromUtc == fromUtc
                     && c.ToUtcExclusive == toUtcExclusive
                     && c.Timezone == timezone
                     && c.VisibilityPolicy == visibilityPolicy
                     && c.InsightScope == insightScope
                     && c.TargetId == targetId
                     && c.DataFingerprint == dataFingerprint
                     && c.GenerationConfigVersion == generationConfigVersion,
                cancellationToken);

    public async Task AddInsightCacheAsync(
        StudentAssessmentInsightCache cache,
        CancellationToken cancellationToken = default) =>
        await context.StudentAssessmentInsightCaches.AddAsync(cache, cancellationToken);

    public void UpdateInsightCache(StudentAssessmentInsightCache cache) =>
        context.StudentAssessmentInsightCaches.Update(cache);

    public Task<StudentAssessmentInsightCache?> GetLatestInsightCacheAsync(
        Guid studentId,
        Guid classId,
        Guid subjectId,
        string insightScope,
        string? targetId,
        CancellationToken cancellationToken = default) =>
        context.StudentAssessmentInsightCaches
            .AsNoTracking()
            .Where(c => c.StudentId == studentId
                        && c.ClassId == classId
                        && c.SubjectId == subjectId
                        && c.InsightScope == insightScope
                        && c.TargetId == targetId)
            .OrderByDescending(c => c.GeneratedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<InsightRefreshTarget>> GetInsightRefreshTargetsAsync(
        Guid? classId = null,
        CancellationToken cancellationToken = default)
    {
        var activeClass = ClassStatus.Active.ToString();
        var activeStudent = ClassStudentStatus.Active.ToString();
        return await context.ClassStudents
            .AsNoTracking()
            .Where(cs => cs.Status == activeStudent && cs.Class.Status == activeClass)
            .Where(cs => classId == null || cs.ClassId == classId)
            .Select(cs => new InsightRefreshTarget(
                cs.ClassId, cs.StudentId, cs.Class.SubjectId, cs.Class.TeacherId, cs.JoinedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<StudentClassNote>> GetStudentClassNotesAsync(
        Guid classId,
        Guid studentId,
        string? q,
        CancellationToken cancellationToken = default)
    {
        var query = context.StudentClassNotes
            .AsNoTracking()
            .Where(n => n.ClassId == classId && n.StudentId == studentId);

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(n =>
                EF.Functions.ILike(n.Title, $"%{term}%")
                || EF.Functions.ILike(n.Content, $"%{term}%"));
        }

        return await query
            .OrderByDescending(n => n.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlySet<Guid>> GetStudentIdsWithNotesAsync(
        Guid classId,
        IReadOnlyCollection<Guid> studentIds,
        CancellationToken cancellationToken = default)
    {
        if (studentIds.Count == 0)
        {
            return new HashSet<Guid>();
        }

        var ids = studentIds.Distinct().ToList();
        var found = await context.StudentClassNotes
            .AsNoTracking()
            .Where(n => n.ClassId == classId && ids.Contains(n.StudentId))
            .Select(n => n.StudentId)
            .Distinct()
            .ToListAsync(cancellationToken);
        return found.ToHashSet();
    }

    public Task<StudentClassNote?> GetStudentClassNoteAsync(
        Guid classId,
        Guid studentId,
        Guid noteId,
        CancellationToken cancellationToken = default) =>
        context.StudentClassNotes.FirstOrDefaultAsync(
            n => n.NoteId == noteId && n.ClassId == classId && n.StudentId == studentId,
            cancellationToken);

    public async Task AddStudentClassNoteAsync(
        StudentClassNote note,
        CancellationToken cancellationToken = default) =>
        await context.StudentClassNotes.AddAsync(note, cancellationToken);

    public void UpdateStudentClassNote(StudentClassNote note) =>
        context.StudentClassNotes.Update(note);

    public void RemoveStudentClassNote(StudentClassNote note) =>
        context.StudentClassNotes.Remove(note);
}
