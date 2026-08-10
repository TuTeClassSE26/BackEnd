using TuteClass.Application.IRepository;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

/// <summary>
/// EF implementation for ITuitionRepository. Put Include/query logic only here.
/// </summary>
public sealed class TuitionRepository(ApplicationDbContext context) : ITuitionRepository
{
    // Keep context for upcoming queries.
    private readonly ApplicationDbContext _context = context;
}
