using TuteClass.Application.IRepository;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

/// <summary>
/// EF implementation for IScheduleRepository. Put Include/query logic only here.
/// </summary>
public sealed class ScheduleRepository(ApplicationDbContext context) : IScheduleRepository
{
    // Keep context for upcoming queries.
    private readonly ApplicationDbContext _context = context;
}
