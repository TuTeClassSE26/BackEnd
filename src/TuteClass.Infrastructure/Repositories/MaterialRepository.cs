using TuteClass.Application.IRepository;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

/// <summary>
/// EF implementation for IMaterialRepository. Put Include/query logic only here.
/// </summary>
public sealed class MaterialRepository(ApplicationDbContext context) : IMaterialRepository
{
    // Keep context for upcoming queries.
    private readonly ApplicationDbContext _context = context;
}
