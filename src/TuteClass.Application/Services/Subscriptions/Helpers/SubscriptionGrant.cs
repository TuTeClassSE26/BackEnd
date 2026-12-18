using TuteClass.Application.IRepository;
using TuteClass.Domain.Entities.Subscriptions;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Subscriptions.Helpers;

/// <summary>What a paid order gives the teacher; shared by the PayOS flow and the admin approval of a reviewed order.</summary>
public static class SubscriptionGrant
{
    /// <summary>
    /// A plan queues a new period after the ones the teacher already has. A credit pack adds its credits to the period
    /// running now (they last until it ends). Returns false when a pack has no running period to add to.
    /// Callers hold the teacher row lock.
    /// </summary>
    public static async Task<bool> ApplyAsync(
        SubscriptionOrder order, ITeacherSubscriptionRepository subscriptions, DateTime now, CancellationToken ct)
    {
        if (order.PlanCode == ServicePlanCode.CreditPack)
        {
            var running = await subscriptions.GetActiveAiPeriodForUpdateAsync(order.TeacherId, now, ct);
            if (running is null) return false;
            running.AiCreditLimit = checked(running.AiCreditLimit + order.AiCredits);
            return true;
        }

        var periods = await subscriptions.GetUpcomingAsync(order.TeacherId, now, ct);
        var start = periods.Select(x => x.EndsAt).Append(now).Max();
        subscriptions.Add(TeacherSubscription.Grant(order, start));
        return true;
    }
}
