using TuteClass.Application.IRepository;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

/// <summary>
/// EF implementation for ICommunicationRepository. Put Include/query logic only here.
/// </summary>
public sealed class CommunicationRepository(ApplicationDbContext context) : ICommunicationRepository
{
    // Keep context for upcoming queries.
    private readonly ApplicationDbContext _context = context;
}
