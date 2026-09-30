using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Entities.Subscriptions;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

public sealed class TeacherSubscriptionRepository(ApplicationDbContext db) : ITeacherSubscriptionRepository
{
    public async Task LockTeacherAsync(Guid teacherId, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("Teacher lock requires a transaction.");
        await db.TeacherProfiles.FromSqlInterpolated($"SELECT * FROM \"TeacherProfiles\" WHERE \"TeacherId\" = {teacherId} FOR UPDATE")
            .AsNoTracking().ToListAsync(ct);
    }
    public async Task<IReadOnlyList<TeacherSubscription>> GetUpcomingAsync(Guid teacherId, DateTime now, CancellationToken ct)
        => await db.Set<TeacherSubscription>().AsNoTracking().Where(x => x.TeacherId == teacherId && x.EndsAt > now)
            .OrderBy(x => x.StartsAt).ToListAsync(ct);
    public async Task<IReadOnlyList<TeacherSubscription>> GetByOrderIdsAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken ct)
        => await db.Set<TeacherSubscription>().AsNoTracking().Where(x => orderIds.Contains(x.SubscriptionOrderId)).ToListAsync(ct);
    public void Add(TeacherSubscription subscription) => db.Add(subscription);
}
