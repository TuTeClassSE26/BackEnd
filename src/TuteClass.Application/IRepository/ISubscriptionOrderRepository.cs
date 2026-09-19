using TuteClass.Domain.Entities.Subscriptions;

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
}
