using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Entities.Subscriptions;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

public sealed class ServicePlanRepository(ApplicationDbContext db) : IServicePlanRepository
{
    public async Task<IReadOnlyList<ServicePlan>> ListAsync(CancellationToken ct)
        => await db.Set<ServicePlan>().AsNoTracking().OrderBy(x => x.DurationMonths).ToListAsync(ct);
    public Task<ServicePlan?> GetAsync(ServicePlanCode code, CancellationToken ct)
        => db.Set<ServicePlan>().SingleOrDefaultAsync(x => x.Code == code, ct);
}
