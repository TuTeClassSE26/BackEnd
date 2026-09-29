using TuteClass.Domain.Common;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Domain.Entities.Subscriptions;

public sealed class TeacherSubscription : SoftDeletableEntity
{
    public Guid TeacherSubscriptionId { get; set; } = Guid.NewGuid();
    public Guid TeacherId { get; set; }
    public TeacherProfile Teacher { get; set; } = null!;
    public Guid SubscriptionOrderId { get; set; }
    public SubscriptionOrder Order { get; set; } = null!;
    public ServicePlanCode PlanCode { get; set; }
    public bool AllowsAi { get; set; }
    public DateTime StartsAt { get; set; }
    public DateTime EndsAt { get; set; }

    public static TeacherSubscription Grant(SubscriptionOrder order, DateTime start) => new()
    {
        TeacherId = order.TeacherId, SubscriptionOrderId = order.SubscriptionOrderId,
        PlanCode = order.PlanCode, AllowsAi = order.AllowsAi,
        StartsAt = start, EndsAt = start.AddMonths(order.DurationMonths)
    };
}
