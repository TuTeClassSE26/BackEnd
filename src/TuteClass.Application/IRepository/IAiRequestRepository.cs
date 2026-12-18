using TuteClass.Domain.Entities.Ai;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.IRepository;

/// <summary>
/// Persistence port for Ai. Add query/command methods here — do not create a duplicate repository interface.
/// </summary>
public interface IAiRequestRepository
{
    Task<int> GetTotalAiRequestsCountAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// USD cost of AI requests in [fromUtc, toUtc), split by the plan the requesting teacher had at that moment.
    /// Only paid plans appear; the rest is the total minus these (see <see cref="GetTotalCostAsync"/>).
    /// </summary>
    Task<IReadOnlyDictionary<ServicePlanCode, decimal>> GetCostByPlanAsync(
        DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default);

    /// <summary>USD cost of every AI request in [fromUtc, toUtc), whatever plan was active.</summary>
    Task<decimal> GetTotalCostAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default);

    Task<(IReadOnlyList<AIRequest> Requests, int TotalCount)> GetAdminPagedRequestsAsync(
        int page,
        int pageSize,
        string? search,
        CancellationToken cancellationToken = default);
}
