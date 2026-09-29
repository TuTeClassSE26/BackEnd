using TuteClass.Domain.Entities.Subscriptions;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.IRepository;

public interface IServicePlanRepository
{
    Task<IReadOnlyList<ServicePlan>> ListAsync(CancellationToken ct);
    Task<ServicePlan?> GetAsync(ServicePlanCode code, CancellationToken ct);
}
