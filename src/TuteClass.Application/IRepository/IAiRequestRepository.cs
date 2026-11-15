using TuteClass.Domain.Entities.Ai;

namespace TuteClass.Application.IRepository;

/// <summary>
/// Persistence port for Ai. Add query/command methods here — do not create a duplicate repository interface.
/// </summary>
public interface IAiRequestRepository
{
    Task<int> GetTotalAiRequestsCountAsync(CancellationToken cancellationToken = default);

    Task<(IReadOnlyList<AIRequest> Requests, int TotalCount)> GetAdminPagedRequestsAsync(
        int page,
        int pageSize,
        string? search,
        CancellationToken cancellationToken = default);
}
