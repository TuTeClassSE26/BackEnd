using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Entities.Subscriptions;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

public sealed class SubscriptionOrderRepository(ApplicationDbContext db) : ISubscriptionOrderRepository
{
    // Financial identities must remain visible to deduplication even after soft deletion.
    private IQueryable<SubscriptionOrder> Orders => db.Set<SubscriptionOrder>().IgnoreQueryFilters().Include(x => x.Payments);
    public Task<SubscriptionOrder?> GetAsync(Guid id, CancellationToken ct) => Orders.SingleOrDefaultAsync(x => x.SubscriptionOrderId == id, ct);
    public Task<SubscriptionOrder?> FindByCodeAsync(long code, CancellationToken ct) => Orders.SingleOrDefaultAsync(x => x.OrderCode == code, ct);
    public Task<SubscriptionOrder?> FindByRequestAsync(Guid teacherId, Guid requestId, CancellationToken ct)
        => Orders.SingleOrDefaultAsync(x => x.TeacherId == teacherId && x.RequestId == requestId, ct);
    public Task<SubscriptionOrder?> FindOpenAsync(Guid teacherId, CancellationToken ct)
        => Orders.FirstOrDefaultAsync(x => x.TeacherId == teacherId && (x.Status == SubscriptionOrderStatus.Creating ||
            x.Status == SubscriptionOrderStatus.Pending || x.Status == SubscriptionOrderStatus.NeedsReview), ct);
    public async Task<IReadOnlyList<SubscriptionOrder>> ListAsync(Guid? teacherId, int skip, int take, CancellationToken ct)
        => await Orders.AsNoTracking().Where(x => teacherId == null || x.TeacherId == teacherId)
            .OrderByDescending(x => x.CreatedAt).ThenBy(x => x.SubscriptionOrderId).Skip(skip).Take(take).ToListAsync(ct);
    public async Task<IReadOnlyList<Guid>> ListForReconciliationAsync(DateTime now, CancellationToken ct)
        => await db.Set<SubscriptionOrder>().Where(x => x.Status != SubscriptionOrderStatus.Paid && x.Status != SubscriptionOrderStatus.Rejected &&
            (x.LastCheckedAt == null || x.LastCheckedAt < now.AddMinutes(-1)) &&
            (x.Status == SubscriptionOrderStatus.Creating || x.Status == SubscriptionOrderStatus.Pending ||
             x.Status == SubscriptionOrderStatus.NeedsReview || x.ExpiresAt > now.AddDays(-7)))
            .OrderBy(x => x.LastCheckedAt).ThenBy(x => x.CreatedAt).Select(x => x.SubscriptionOrderId).Take(50).ToListAsync(ct);
    /// <summary>
    /// PayOS keeps every order code ever used by the merchant account, so a database that is rebuilt (or a second
    /// environment on the same account) must not hand out codes again. The sequence only breaks ties inside one second.
    /// </summary>
    public async Task<long> NextOrderCodeAsync(CancellationToken ct)
    {
        var next = (await db.Database.SqlQueryRaw<long>("SELECT nextval('\"SubscriptionOrderCodes\"') AS \"Value\"").ToListAsync(ct)).Single();
        return DateTimeOffset.UtcNow.ToUnixTimeSeconds() * 1000 + next % 1000;
    }
    public void Add(SubscriptionOrder order) => db.Add(order);
    public async Task MarkCheckedAsync(Guid id, DateTime now, CancellationToken ct)
        => await db.Set<SubscriptionOrder>().Where(x => x.SubscriptionOrderId == id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.LastCheckedAt, now), ct);
    public void AddPayment(SubscriptionPayment payment) => db.Add(payment);

    public async Task<(long TotalRevenue, IReadOnlyList<SubscriptionOrder> PaidOrdersSince)> GetRevenueStatsAsync(DateTime sinceUtc, CancellationToken ct)
    {
        var paid = db.Set<SubscriptionOrder>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(x => x.Status == SubscriptionOrderStatus.Paid);

        var totalRevenue = await paid.SumAsync(x => (long)x.AmountVnd, ct);
        var paidOrdersSince = await paid
            .Where(x => (x.PaidAt ?? x.CreatedAt) >= sinceUtc)
            .ToListAsync(ct);

        return (totalRevenue, paidOrdersSince);
    }

    public async Task<IReadOnlyList<(ServicePlanCode PlanCode, int Orders, long RevenueVnd)>> GetRevenueByPlanAsync(
        DateTime fromUtc, DateTime toUtc, CancellationToken ct)
    {
        // Same month rule as the overview chart: payment time, falling back to creation time.
        var rows = await db.Set<SubscriptionOrder>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(x => x.Status == SubscriptionOrderStatus.Paid
                && (x.PaidAt ?? x.CreatedAt) >= fromUtc && (x.PaidAt ?? x.CreatedAt) < toUtc)
            .GroupBy(x => x.PlanCode)
            .Select(g => new { PlanCode = g.Key, Orders = g.Count(), Revenue = g.Sum(x => (long)x.AmountVnd) })
            .ToListAsync(ct);
        return rows.Select(r => (r.PlanCode, r.Orders, r.Revenue)).ToList();
    }

    public async Task<(IReadOnlyList<SubscriptionOrder> Orders, int TotalCount)> GetAdminPagedOrdersAsync(
        int page,
        int pageSize,
        string? status,
        string? search,
        CancellationToken ct)
    {
        var query = db.Set<SubscriptionOrder>()
            .IgnoreQueryFilters()
            .Include(x => x.Teacher)
                .ThenInclude(t => t.User)
            .Include(x => x.Plan)
            .Include(x => x.Payments)
            .AsNoTracking();

        if (!string.IsNullOrWhiteSpace(status))
        {
            // "Unsuccessful" groups every order that did not end in a plan and does not need an admin decision.
            if (string.Equals(status, "Unsuccessful", StringComparison.OrdinalIgnoreCase))
                query = query.Where(x => x.Status != SubscriptionOrderStatus.Paid && x.Status != SubscriptionOrderStatus.NeedsReview);
            else if (Enum.TryParse<SubscriptionOrderStatus>(status, ignoreCase: true, out var statusEnum))
                query = query.Where(x => x.Status == statusEnum);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLower();
            query = query.Where(x =>
                x.Teacher.User.FullName.ToLower().Contains(s) ||
                x.Teacher.User.Email.ToLower().Contains(s) ||
                x.OrderCode.ToString().Contains(s));
        }

        var totalCount = await query.CountAsync(ct);
        var orders = await query
            .OrderByDescending(x => x.CreatedAt)
            .ThenBy(x => x.SubscriptionOrderId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return (orders, totalCount);
    }
}
