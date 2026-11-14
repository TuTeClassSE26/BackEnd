using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Entities.Ai;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

/// <summary>
/// EF implementation for IAiRequestRepository. Put Include/query logic only here.
/// </summary>
public sealed class AiRequestRepository(ApplicationDbContext context) : IAiRequestRepository
{
    private readonly ApplicationDbContext _context = context;

    public async Task<int> GetTotalAiRequestsCountAsync(CancellationToken cancellationToken = default)
    {
        return await _context.AIRequests.CountAsync(cancellationToken);
    }

    public async Task<(IReadOnlyList<AIRequest> Requests, int TotalCount)> GetAdminPagedRequestsAsync(
        int page,
        int pageSize,
        string? search,
        CancellationToken cancellationToken = default)
    {
        var query = _context.AIRequests
            .AsNoTracking()
            .Include(r => r.User)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLower();
            query = query.Where(r =>
                r.User.FullName.ToLower().Contains(s) ||
                r.User.Email.ToLower().Contains(s) ||
                r.FeatureType.ToLower().Contains(s));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var requests = await query
            .OrderByDescending(r => r.CreatedAt)
            .ThenBy(r => r.AIRequestId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (requests, totalCount);
    }
}
