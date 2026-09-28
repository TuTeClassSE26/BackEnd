using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TuteClass.Domain.Entities.Subscriptions;
using TuteClass.Domain.Enums;

namespace TuteClass.Infrastructure.Persistence.Seeders;

/// <summary>
/// Grants the demo teacher an active Monthly period so AI exam import works without PayOS.
/// Renews the fixed seed period only after it has ended.
/// </summary>
public sealed class TeacherSubscriptionSeeder(ILogger<TeacherSubscriptionSeeder> logger) : IDataSeeder
{
    public int Order => 32;

    public async Task SeedAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        var teacherExists = await db.TeacherProfiles
            .IgnoreQueryFilters()
            .AnyAsync(
                t => t.TeacherId == SeedConstants.TeacherProfileId && !t.IsDeleted,
                cancellationToken);

        if (!teacherExists)
        {
            logger.LogInformation("TeacherSubscriptionSeeder: demo teacher profile missing. Skipping.");
            return;
        }

        var planId = await db.Set<ServicePlan>()
            .IgnoreQueryFilters()
            .Where(p => p.Code == ServicePlanCode.Monthly && !p.IsDeleted)
            .Select(p => (Guid?)p.ServicePlanId)
            .FirstOrDefaultAsync(cancellationToken);

        if (planId is null)
        {
            logger.LogWarning("TeacherSubscriptionSeeder: Monthly plan missing. Skipping.");
            return;
        }

        var now = DateTime.UtcNow;
        var subscription = await db.Set<TeacherSubscription>()
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                s => s.TeacherSubscriptionId == SeedConstants.SeedTeacherMonthlySubscriptionId,
                cancellationToken);

        if (subscription is not null && !subscription.IsDeleted && subscription.AllowsAi && subscription.EndsAt > now)
        {
            logger.LogInformation("TeacherSubscriptionSeeder: demo monthly subscription already active.");
            return;
        }

        var hasOtherActivePlan = await db.Set<TeacherSubscription>()
            .IgnoreQueryFilters()
            .AnyAsync(
                s => s.TeacherId == SeedConstants.TeacherProfileId
                     && s.TeacherSubscriptionId != SeedConstants.SeedTeacherMonthlySubscriptionId
                     && !s.IsDeleted
                     && s.AllowsAi
                     && s.StartsAt <= now
                     && s.EndsAt > now,
                cancellationToken);

        if (hasOtherActivePlan)
        {
            logger.LogInformation("TeacherSubscriptionSeeder: demo teacher already has another active paid plan.");
            return;
        }

        await EnsurePaidOrderAsync(db, planId.Value, now, cancellationToken);

        var endsAt = now.AddMonths(1);
        if (subscription is null)
        {
            db.Set<TeacherSubscription>().Add(new TeacherSubscription
            {
                TeacherSubscriptionId = SeedConstants.SeedTeacherMonthlySubscriptionId,
                TeacherId = SeedConstants.TeacherProfileId,
                SubscriptionOrderId = SeedConstants.SeedTeacherMonthlyOrderId,
                PlanCode = ServicePlanCode.Monthly,
                AllowsAi = true,
                StartsAt = now,
                EndsAt = endsAt,
                CreatedAt = now,
                IsDeleted = false
            });
            logger.LogInformation("TeacherSubscriptionSeeder: granted Monthly until {EndsAt:o}.", endsAt);
        }
        else
        {
            subscription.TeacherId = SeedConstants.TeacherProfileId;
            subscription.SubscriptionOrderId = SeedConstants.SeedTeacherMonthlyOrderId;
            subscription.PlanCode = ServicePlanCode.Monthly;
            subscription.AllowsAi = true;
            subscription.StartsAt = now;
            subscription.EndsAt = endsAt;
            subscription.IsDeleted = false;
            subscription.DeletedAt = null;
            subscription.DeletedByUserId = null;
            subscription.UpdatedAt = now;
            logger.LogInformation("TeacherSubscriptionSeeder: renewed Monthly until {EndsAt:o}.", endsAt);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static async Task EnsurePaidOrderAsync(
        ApplicationDbContext db,
        Guid planId,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var order = await db.Set<SubscriptionOrder>()
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                o => o.SubscriptionOrderId == SeedConstants.SeedTeacherMonthlyOrderId,
                cancellationToken);

        if (order is null)
        {
            db.Set<SubscriptionOrder>().Add(new SubscriptionOrder
            {
                SubscriptionOrderId = SeedConstants.SeedTeacherMonthlyOrderId,
                TeacherId = SeedConstants.TeacherProfileId,
                ServicePlanId = planId,
                RequestId = SeedConstants.SeedTeacherMonthlyRequestId,
                OrderCode = SeedConstants.SeedTeacherMonthlyOrderCode,
                PlanCode = ServicePlanCode.Monthly,
                AmountVnd = SeedConstants.SeedTeacherMonthlyAmountVnd,
                DurationMonths = 1,
                AllowsAi = true,
                Status = SubscriptionOrderStatus.Paid,
                ExpiresAt = now,
                PaidAt = now,
                CreatedAt = now,
                IsDeleted = false
            });
            return;
        }

        if (order.IsDeleted)
        {
            order.IsDeleted = false;
            order.DeletedAt = null;
            order.DeletedByUserId = null;
            order.UpdatedAt = now;
        }

        if (order.Status != SubscriptionOrderStatus.Paid)
        {
            order.Status = SubscriptionOrderStatus.Paid;
            order.PaidAt ??= now;
            order.UpdatedAt = now;
        }
    }
}
