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

    /// <summary>AI credits available for the whole period; admins may change it per teacher.</summary>
    public int AiCreditLimit { get; set; }

    /// <summary>Credits charged for finished AI work. May exceed the limit by a small overrun.</summary>
    public int AiCreditsUsed { get; set; }

    /// <summary>Credits held by AI work still running.</summary>
    public int AiCreditsReserved { get; set; }

    public int AiCreditsAvailable => Math.Max(0, AiCreditLimit - AiCreditsUsed - AiCreditsReserved);

    public static TeacherSubscription Grant(SubscriptionOrder order, DateTime start) => new()
    {
        TeacherId = order.TeacherId, SubscriptionOrderId = order.SubscriptionOrderId,
        PlanCode = order.PlanCode, AllowsAi = order.AllowsAi,
        StartsAt = start, EndsAt = start.AddMonths(order.DurationMonths),
        AiCreditLimit = order.AiCredits
    };
}
