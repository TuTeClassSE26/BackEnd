using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Subscriptions;

public sealed class SubscriptionPayment : SoftDeletableEntity
{
    public Guid SubscriptionPaymentId { get; set; } = Guid.NewGuid();
    public Guid SubscriptionOrderId { get; set; }
    public SubscriptionOrder Order { get; set; } = null!;
    public string Reference { get; set; } = string.Empty;
    public long AmountVnd { get; set; }
    public string Currency { get; set; } = string.Empty;
    public DateTime PaidAt { get; set; }
}
