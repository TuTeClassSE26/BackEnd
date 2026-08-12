using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Entities.Subjects;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

/// <summary>
/// EF implementation for ISubjectRepository. Put Include/query logic only here.
/// </summary>
public sealed class SubjectRepository(ApplicationDbContext context) : ISubjectRepository
{
    private readonly ApplicationDbContext _context = context;

    public async Task<IReadOnlyList<Subject>> GetAllActiveAsync(
        CancellationToken cancellationToken = default)
    {
        return await _context.Subjects
            .AsNoTracking()
            .Where(subject => subject.Status == SubjectStatus.Active.ToString())
            .OrderBy(subject => subject.SubjectName)
            .ThenBy(subject => subject.SubjectId)
            .ToListAsync(cancellationToken);
    }

    public async Task<Subject?> GetByIdAsync(Guid subjectId, CancellationToken cancellationToken = default)
    {
        return await _context.Subjects
            .FirstOrDefaultAsync(s => s.SubjectId == subjectId, cancellationToken);
    }
}
