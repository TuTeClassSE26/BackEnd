using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Entities.Subscriptions;
using TuteClass.Domain.Enums;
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
    public async Task<ActivePlanStats> GetActivePlanStatsAsync(
        DateTime now, int expiringDays, int lowCreditsPercent, CancellationToken ct)
    {
        var soon = now.AddDays(expiringDays);
        var active = db.Set<TeacherSubscription>().AsNoTracking()
            .Where(x => x.AllowsAi && x.StartsAt <= now && x.EndsAt > now);
        var monthly = await active.Where(x => x.PlanCode == ServicePlanCode.Monthly).Select(x => x.TeacherId).Distinct().CountAsync(ct);
        var yearly = await active.Where(x => x.PlanCode == ServicePlanCode.Yearly).Select(x => x.TeacherId).Distinct().CountAsync(ct);
        var expiring = await active.Where(x => x.EndsAt <= soon).Select(x => x.TeacherId).Distinct().CountAsync(ct);
        var low = await active
            .Where(x => (x.AiCreditLimit - x.AiCreditsUsed - x.AiCreditsReserved) * 100 < x.AiCreditLimit * lowCreditsPercent)
            .Select(x => x.TeacherId).Distinct().CountAsync(ct);
        var credits = await active
            .GroupBy(x => x.PlanCode)
            .Select(g => new { Plan = g.Key, Granted = g.Sum(x => (long)x.AiCreditLimit), Used = g.Sum(x => (long)x.AiCreditsUsed) })
            .ToListAsync(ct);
        long Granted(ServicePlanCode code) => credits.Where(c => c.Plan == code).Sum(c => c.Granted);
        long Used(ServicePlanCode code) => credits.Where(c => c.Plan == code).Sum(c => c.Used);
        return new ActivePlanStats(
            monthly, yearly, expiring, low,
            Granted(ServicePlanCode.Monthly), Used(ServicePlanCode.Monthly),
            Granted(ServicePlanCode.Yearly), Used(ServicePlanCode.Yearly));
    }
    public async Task<IReadOnlyList<TeacherSubscription>> GetActiveAiPeriodsAsync(
        IReadOnlyCollection<Guid> teacherIds, DateTime now, CancellationToken ct)
        => teacherIds.Count == 0
            ? []
            : await db.Set<TeacherSubscription>().AsNoTracking()
                .Where(x => teacherIds.Contains(x.TeacherId) && x.AllowsAi && x.StartsAt <= now && x.EndsAt > now)
                .OrderBy(x => x.StartsAt).ToListAsync(ct);
    public async Task<TeacherSubscription?> GetActiveAiPeriodForUpdateAsync(Guid teacherId, DateTime now, CancellationToken ct)
        => await db.Set<TeacherSubscription>()
            .Where(x => x.TeacherId == teacherId && x.AllowsAi && x.StartsAt <= now && x.EndsAt > now)
            .OrderBy(x => x.StartsAt).FirstOrDefaultAsync(ct);
    public void Add(TeacherSubscription subscription) => db.Add(subscription);
}
