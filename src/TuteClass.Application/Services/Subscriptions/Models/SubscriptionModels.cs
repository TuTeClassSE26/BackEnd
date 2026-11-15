using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Subscriptions.Models;

public sealed record PlanDto(string Code, string Name, int PriceVnd, int DurationMonths, bool AllowsAi, bool IsAvailable, int AiCreditQuota);
public sealed record SubscriptionPeriodDto(string PlanCode, DateTime StartsAt, DateTime EndsAt);
public sealed record MySubscriptionDto(string PlanCode, bool AllowsAi, DateTime? EndsAt, IReadOnlyList<SubscriptionPeriodDto> Scheduled);
public sealed record CreateSubscriptionOrderInput(ServicePlanCode PlanCode, Guid RequestId);
/// <param name="AiCreditQuota">Credits for each new period of the plan; null keeps the current quota.</param>
public sealed record UpdateServicePlanInput(ServicePlanCode PlanCode, int PriceVnd, bool IsAvailable, int? AiCreditQuota = null);
public sealed record OrderDto(Guid OrderId, Guid TeacherId, string PlanCode, int AmountVnd, int DurationMonths,
    string Status, long OrderCode, string? CheckoutUrl, DateTime CreatedAt, DateTime ExpiresAt, DateTime? PaidAt, string? ReviewReason,
    IReadOnlyList<SubscriptionPaymentDto> Payments, DateTime? SubscriptionStartsAt = null, DateTime? SubscriptionEndsAt = null);
public sealed record SubscriptionPaymentDto(string Reference, long AmountVnd, string Currency, DateTime PaidAt);
