namespace TuteClass.Domain.Enums;

public enum ServicePlanCode {
    Free,
    Monthly,
    Yearly,
    /// <summary>Extra AI credits bought on top of the current plan; not a period, only adds credits to the running one.</summary>
    CreditPack
}
