using Microsoft.EntityFrameworkCore;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Enums;

namespace TuteClass.Infrastructure.Repositories;

public sealed partial class AssignmentRepository
{
    public async Task LockAssignmentBankAsync(Guid teacherId, CancellationToken cancellationToken = default)
    {
        if (context.Database.IsRelational())
        {
            if (context.Database.CurrentTransaction is null)
                throw new InvalidOperationException("Bank locking requires a transaction.");
            var key = $"assignment-bank:{teacherId}";
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken);
        }
        // Never use a pre-lock snapshot from an earlier call on the same scoped context.
        foreach (var entry in context.ChangeTracker.Entries<AssignmentFolder>()
                     .Where(e => e.Entity.TeacherId == teacherId).ToList())
            entry.State = EntityState.Detached;
        foreach (var entry in context.ChangeTracker.Entries<Assignment>()
                     .Where(e => e.Entity.CreatedByTeacherId == teacherId).ToList())
            entry.State = EntityState.Detached;
    }

    public Task<List<AssignmentFolder>> GetBankFoldersAsync(Guid teacherId, CancellationToken cancellationToken = default)
        => context.AssignmentFolders.Where(f => f.TeacherId == teacherId).ToListAsync(cancellationToken);

    public Task<AssignmentFolder?> GetBankFolderAsync(Guid folderId, CancellationToken cancellationToken = default)
        => context.AssignmentFolders.SingleOrDefaultAsync(f => f.FolderId == folderId, cancellationToken);

    public async Task AddBankFolderAsync(AssignmentFolder folder, CancellationToken cancellationToken = default)
        => await context.AssignmentFolders.AddAsync(folder, cancellationToken);

    // Deliberately no required Class join: a class soft delete must not hide bank metadata.
    public Task<Assignment?> GetBankAssignmentAsync(Guid assignmentId, CancellationToken cancellationToken = default)
        => context.Assignments.SingleOrDefaultAsync(a => a.AssignmentId == assignmentId, cancellationToken);

    private IQueryable<Assignment> BankAssignments(Guid teacherId)
        => context.Assignments.AsNoTracking().Where(a => a.CreatedByTeacherId == teacherId
            && a.SourceAssignmentId == null // copies given again from the bank are not bank items
            && !a.IsRemovedFromBank && (a.Status == AssignmentStatuses.Published || a.Status == AssignmentStatuses.Closed));

    public async Task<AssignmentBankPage> GetBankPageAsync(Guid teacherId, Guid? folderId, string? search,
        int page, int pageSize, (Guid SubjectId, string GradeLevel)? classScope = null, CancellationToken cancellationToken = default)
    {
        var query = BankAssignments(teacherId).Where(a => a.FolderId == folderId);
        if (classScope is { } scope)
            query = query.Where(a => context.Classes.IgnoreQueryFilters()
                .Any(c => c.ClassId == a.ClassId && c.SubjectId == scope.SubjectId && c.GradeLevel == scope.GradeLevel));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(a => a.Title.ToLower().Contains(term));
        }
        var count = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(a => a.CreatedAt).ThenBy(a => a.AssignmentId)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(a => new BankAssignmentDto(a.AssignmentId, a.Title, a.FolderId, a.Status,
                a.ClassId, a.SessionId, a.LessonId, a.CreatedAt, a.ConcurrencyToken,
                // Subqueries, not the Class navigation: a class soft delete must not hide bank rows.
                context.Classes.IgnoreQueryFilters().Where(c => c.ClassId == a.ClassId).Select(c => c.ClassName).FirstOrDefault(),
                a.IsExam,
                context.AssignmentQuestions.Count(q => q.AssignmentId == a.AssignmentId && !q.IsDeleted),
                context.Assignments.Count(c => c.SourceAssignmentId == a.AssignmentId)))
            .ToListAsync(cancellationToken);
        return new(items, count, page, pageSize);
    }

    public Task<Dictionary<Guid, int>> GetBankFolderCountsAsync(Guid teacherId, CancellationToken cancellationToken = default)
        => BankAssignments(teacherId).Where(a => a.FolderId != null).GroupBy(a => a.FolderId!.Value)
            .Select(g => new { Id = g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Id, g => g.Count, cancellationToken);

    public Task<Assignment?> GetBankSourceWithContentAsync(Guid assignmentId, CancellationToken cancellationToken = default)
        => context.Assignments.AsNoTracking()
            .Include(a => a.Questions).ThenInclude(q => q.Options)
            .Include(a => a.Questions).ThenInclude(q => q.QuestionTopics)
            .Include(a => a.Attachments)
            .AsSplitQuery()
            .SingleOrDefaultAsync(a => a.AssignmentId == assignmentId, cancellationToken);

    public async Task<IReadOnlyList<BankReuseDto>> GetBankReusesAsync(Guid sourceAssignmentId, CancellationToken cancellationToken = default)
        => await context.Assignments.AsNoTracking()
            .Where(a => a.SourceAssignmentId == sourceAssignmentId)
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => new BankReuseDto(a.AssignmentId, a.ClassId,
                context.Classes.IgnoreQueryFilters().Where(c => c.ClassId == a.ClassId).Select(c => c.ClassName).FirstOrDefault(),
                context.ClassSessions.IgnoreQueryFilters().Where(s => s.SessionId == a.SessionId).Select(s => (DateTime?)s.StartDateTime).FirstOrDefault(),
                a.Deadline, a.Status, a.CreatedAt))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<BankReuseTargetDto>> GetBankReuseTargetsAsync(Guid teacherId, Guid subjectId, string gradeLevel,
        Guid originalClassId, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
    {
        var classes = await context.Classes.AsNoTracking()
            .Where(c => c.TeacherId == teacherId && c.SubjectId == subjectId && c.GradeLevel == gradeLevel
                        && c.Status != nameof(ClassStatus.Cancelled) && c.Status != nameof(ClassStatus.Completed))
            .OrderBy(c => c.ClassName)
            .Select(c => new { c.ClassId, c.ClassName })
            .ToListAsync(cancellationToken);
        var classIds = classes.Select(c => c.ClassId).ToList();
        var scheduled = nameof(SessionStatus.Scheduled);
        var sessions = await context.ClassSessions.AsNoTracking()
            .Where(s => classIds.Contains(s.ClassId) && s.Status == scheduled && s.StartDateTime > fromUtc && s.StartDateTime <= toUtc)
            .OrderBy(s => s.StartDateTime)
            .Select(s => new
            {
                s.ClassId,
                Session = new BankReuseSessionDto(s.SessionId, s.StartDateTime, s.EndDateTime,
                    context.Lessons.Where(l => l.SessionId == s.SessionId).Select(l => l.Title).FirstOrDefault())
            })
            .ToListAsync(cancellationToken);
        var byClass = sessions.ToLookup(s => s.ClassId, s => s.Session);
        return classes
            .Select(c => new BankReuseTargetDto(c.ClassId, c.ClassName, c.ClassId == originalClassId, byClass[c.ClassId].ToList()))
            .OrderByDescending(c => c.IsOriginalClass)
            .ToList();
    }

    public async Task<(string? ClassName, Guid SubjectId, string GradeLevel)?> GetClassFactsAsync(Guid classId, CancellationToken cancellationToken = default)
    {
        var row = await context.Classes.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.ClassId == classId)
            .Select(c => new { c.ClassName, c.SubjectId, c.GradeLevel })
            .FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : (row.ClassName, row.SubjectId, row.GradeLevel);
    }

    public Task<List<Assignment>> GetAssignmentsInBankFoldersAsync(Guid teacherId, IReadOnlyCollection<Guid> folderIds,
        CancellationToken cancellationToken = default)
        // Include tombstones solely to detach their folder references and avoid dangling restores.
        => context.Assignments.IgnoreQueryFilters().Where(a => a.CreatedByTeacherId == teacherId
            && a.FolderId.HasValue && folderIds.Contains(a.FolderId.Value)).ToListAsync(cancellationToken);
}
