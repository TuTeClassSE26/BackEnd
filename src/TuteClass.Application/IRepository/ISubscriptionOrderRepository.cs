using TuteClass.Domain.Entities.Subscriptions;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.IRepository;

public interface ISubscriptionOrderRepository
{
    Task<SubscriptionOrder?> GetAsync(Guid id, CancellationToken ct);
    Task<SubscriptionOrder?> FindByCodeAsync(long code, CancellationToken ct);
    Task<SubscriptionOrder?> FindByRequestAsync(Guid teacherId, Guid requestId, CancellationToken ct);
    Task<SubscriptionOrder?> FindOpenAsync(Guid teacherId, CancellationToken ct);
    Task<IReadOnlyList<SubscriptionOrder>> ListAsync(Guid? teacherId, int skip, int take, CancellationToken ct);
    Task<IReadOnlyList<Guid>> ListForReconciliationAsync(DateTime now, CancellationToken ct);
    Task<long> NextOrderCodeAsync(CancellationToken ct);
    Task MarkCheckedAsync(Guid id, DateTime now, CancellationToken ct);
    void Add(SubscriptionOrder order);
    void AddPayment(SubscriptionPayment payment);

    /// <summary>
    /// Total paid revenue plus the paid orders whose payment time is on or after <paramref name="sinceUtc"/>.
    /// </summary>
    Task<(long TotalRevenue, IReadOnlyList<SubscriptionOrder> PaidOrdersSince)> GetRevenueStatsAsync(DateTime sinceUtc, CancellationToken ct);

    /// <summary>Paid orders (count and revenue) per plan whose payment time falls in [fromUtc, toUtc).</summary>
    Task<IReadOnlyList<(ServicePlanCode PlanCode, int Orders, long RevenueVnd)>> GetRevenueByPlanAsync(
        DateTime fromUtc, DateTime toUtc, CancellationToken ct);

    Task<(IReadOnlyList<SubscriptionOrder> Orders, int TotalCount)> GetAdminPagedOrdersAsync(
        int page,
        int pageSize,
        string? status,
        string? search,
        CancellationToken ct);
}
