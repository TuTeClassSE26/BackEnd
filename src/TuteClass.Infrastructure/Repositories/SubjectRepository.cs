using TuteClass.Application.IRepository;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

/// <summary>
/// EF implementation for ISubjectRepository. Put Include/query logic only here.
/// </summary>
public sealed class SubjectRepository(ApplicationDbContext context) : ISubjectRepository
{
    // Keep context for upcoming queries.
    private readonly ApplicationDbContext _context = context;
}
