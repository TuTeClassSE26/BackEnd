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
            && !a.IsRemovedFromBank && (a.Status == AssignmentStatuses.Published || a.Status == AssignmentStatuses.Closed));

    public async Task<AssignmentBankPage> GetBankPageAsync(Guid teacherId, Guid? folderId, string? search,
        int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var query = BankAssignments(teacherId).Where(a => a.FolderId == folderId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(a => a.Title.ToLower().Contains(term));
        }
        var count = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(a => a.CreatedAt).ThenBy(a => a.AssignmentId)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(a => new BankAssignmentDto(a.AssignmentId, a.Title, a.FolderId, a.Status,
                a.ClassId, a.SessionId, a.LessonId, a.CreatedAt, a.ConcurrencyToken)).ToListAsync(cancellationToken);
        return new(items, count, page, pageSize);
    }

    public Task<Dictionary<Guid, int>> GetBankFolderCountsAsync(Guid teacherId, CancellationToken cancellationToken = default)
        => BankAssignments(teacherId).Where(a => a.FolderId != null).GroupBy(a => a.FolderId!.Value)
            .Select(g => new { Id = g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Id, g => g.Count, cancellationToken);

    public Task<List<Assignment>> GetAssignmentsInBankFoldersAsync(Guid teacherId, IReadOnlyCollection<Guid> folderIds,
        CancellationToken cancellationToken = default)
        // Include tombstones solely to detach their folder references and avoid dangling restores.
        => context.Assignments.IgnoreQueryFilters().Where(a => a.CreatedByTeacherId == teacherId
            && a.FolderId.HasValue && folderIds.Contains(a.FolderId.Value)).ToListAsync(cancellationToken);
}
