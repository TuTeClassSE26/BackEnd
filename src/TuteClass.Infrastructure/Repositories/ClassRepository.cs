using TuteClass.Application.IRepository;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

/// <summary>
/// EF implementation for IClassRepository. Put Include/query logic only here.
/// </summary>
public sealed class ClassRepository(ApplicationDbContext context) : IClassRepository
{
    // Keep context for upcoming queries.
    private readonly ApplicationDbContext _context = context;
}
