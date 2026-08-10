using TuteClass.Application.IRepository;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

/// <summary>
/// EF implementation for IAnalyticsRepository. Put Include/query logic only here.
/// </summary>
public sealed class AnalyticsRepository(ApplicationDbContext context) : IAnalyticsRepository
{
    // Keep context for upcoming queries.
    private readonly ApplicationDbContext _context = context;
}
