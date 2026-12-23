namespace TuteClass.API.Contracts.Subscriptions;

public sealed record UpdateServicePlanRequest(int PriceVnd, bool IsAvailable, int? AiCreditQuota = null);
