using TuteClass.Domain.Common;
using TuteClass.Domain.Enums;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Domain.Entities.Subscriptions;

public sealed class SubscriptionOrder : SoftDeletableEntity
{
    public Guid SubscriptionOrderId { get; set; } = Guid.NewGuid();
    public Guid TeacherId { get; set; }
    public TeacherProfile Teacher { get; set; } = null!;
    public Guid ServicePlanId { get; set; }
    public ServicePlan Plan { get; set; } = null!;
    public Guid RequestId { get; set; }
    public long OrderCode { get; set; }
    public ServicePlanCode PlanCode { get; set; }
    public int AmountVnd { get; set; }
    public int DurationMonths { get; set; }
    public bool AllowsAi { get; set; }
    /// <summary>Plan credit quota snapshotted when the order was created, like the price.</summary>
    public int AiCredits { get; set; }
    public SubscriptionOrderStatus Status { get; set; } = SubscriptionOrderStatus.Creating;
    public string? PaymentLinkId { get; set; }
    public string? CheckoutUrl { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public DateTime? LastCheckedAt { get; set; }
    public string? ReviewReason { get; set; }
    public ICollection<SubscriptionPayment> Payments { get; set; } = [];
}
