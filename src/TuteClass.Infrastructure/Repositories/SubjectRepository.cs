using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Entities.Subjects;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

/// <summary>
/// EF implementation for ISubjectRepository. Put Include/query logic only here.
/// </summary>
public sealed class SubjectRepository(ApplicationDbContext context) : ISubjectRepository
{
    private readonly ApplicationDbContext _context = context;

    public async Task<Subject?> GetByIdAsync(Guid subjectId, CancellationToken cancellationToken = default)
    {
        return await _context.Subjects
            .FirstOrDefaultAsync(s => s.SubjectId == subjectId, cancellationToken);
    }
}
