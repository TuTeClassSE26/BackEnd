using TuteClass.Application.IRepository;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

/// <summary>
/// EF implementation for IAiRequestRepository. Put Include/query logic only here.
/// </summary>
public sealed class AiRequestRepository(ApplicationDbContext context) : IAiRequestRepository
{
    // Keep context for upcoming queries.
    private readonly ApplicationDbContext _context = context;
}
