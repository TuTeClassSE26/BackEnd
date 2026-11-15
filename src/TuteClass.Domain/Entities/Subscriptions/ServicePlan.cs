using TuteClass.Domain.Common;
using TuteClass.Domain.Enums;

namespace TuteClass.Domain.Entities.Subscriptions;

public sealed class ServicePlan : AuditableEntity
{
    public Guid ServicePlanId { get; set; } = Guid.NewGuid();
    public ServicePlanCode Code { get; set; }
    public string Name { get; set; } = string.Empty;
    public int PriceVnd { get; set; }
    public int DurationMonths { get; set; }
    public bool AllowsAi { get; set; }
    public bool IsAvailable { get; set; }
    /// <summary>AI credits granted for each purchased period of this plan (whole period, not per month).</summary>
    public int AiCreditQuota { get; set; }
}
