using TuteClass.Application.Common.Models.Payments;

namespace TuteClass.Application.Common.Interfaces;

public interface IPaymentGateway
{
    bool IsEnabled { get; }
    Task<PaymentLinkResult> CreateAsync(PaymentLinkInput input, CancellationToken ct);
    Task<PaymentLinkResult?> GetAsync(long orderCode, CancellationToken ct);
    Task<PaymentLinkResult> CancelAsync(long orderCode, CancellationToken ct);
    Task<VerifiedPaymentWebhook> VerifyWebhookAsync(string json, CancellationToken ct);
}
