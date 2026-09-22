namespace TuteClass.Application.Common.Models.Payments;

public sealed record PaymentLinkInput(long OrderCode, int AmountVnd, DateTime ExpiresAt);
public sealed record GatewayTransaction(string Reference, long AmountVnd, string Currency, DateTime PaidAt);
public sealed record PaymentLinkResult(long OrderCode, string PaymentLinkId, string Status,
    long AmountVnd, long AmountPaid, string? CheckoutUrl, IReadOnlyList<GatewayTransaction> Transactions);
public sealed record VerifiedPaymentWebhook(long OrderCode, string PaymentLinkId, bool Success);
