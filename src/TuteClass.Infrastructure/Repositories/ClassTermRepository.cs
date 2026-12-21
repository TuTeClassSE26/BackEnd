using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.ClassTerms.Models;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

public sealed class ClassTermRepository(ApplicationDbContext context) : IClassTermRepository
{
    public async Task<IReadOnlyList<ClassTermDto>> GetByTeacherAsync(Guid teacherId, CancellationToken cancellationToken = default)
    {
        return await context.ClassTerms
            .AsNoTracking()
            .Where(t => t.TeacherId == teacherId)
            .OrderByDescending(t => t.StartDate)
            .ThenBy(t => t.Name)
            .Select(t => new ClassTermDto(
                t.TermId,
                t.Name,
                t.StartDate,
                t.EndDate,
                t.Classes.Count()))
            .ToListAsync(cancellationToken);
    }

    public Task<ClassTerm?> GetOwnedAsync(Guid termId, Guid teacherId, CancellationToken cancellationToken = default)
        => context.ClassTerms.FirstOrDefaultAsync(t => t.TermId == termId && t.TeacherId == teacherId, cancellationToken);

    public Task<bool> ExistsByNormalizedNameAsync(Guid teacherId, string normalizedName, Guid? excludeTermId, CancellationToken cancellationToken = default)
        => context.ClassTerms.AsNoTracking().AnyAsync(
            t => t.TeacherId == teacherId && t.NormalizedName == normalizedName && (excludeTermId == null || t.TermId != excludeTermId),
            cancellationToken);

    public async Task AddAsync(ClassTerm term, CancellationToken cancellationToken = default)
        => await context.ClassTerms.AddAsync(term, cancellationToken);

    public Task<int> UnassignClassesAsync(Guid termId, CancellationToken cancellationToken = default)
        => context.Classes
            .Where(c => c.TermId == termId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.TermId, (Guid?)null), cancellationToken);

    public Task<ClassEntity?> GetOwnedClassAsync(Guid classId, Guid teacherId, CancellationToken cancellationToken = default)
        => context.Classes.FirstOrDefaultAsync(c => c.ClassId == classId && c.TeacherId == teacherId, cancellationToken);
}
