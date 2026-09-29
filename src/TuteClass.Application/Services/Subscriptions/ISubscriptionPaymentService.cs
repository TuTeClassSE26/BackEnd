using TuteClass.Application.Services.Subscriptions.Models;

namespace TuteClass.Application.Services.Subscriptions;

public interface ISubscriptionPaymentService
{
    Task<OrderDto> CreateAsync(CreateSubscriptionOrderInput input, CancellationToken ct);
    Task<OrderDto> GetAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<OrderDto>> ListAsync(int page, int pageSize, bool admin, Guid? teacherId, CancellationToken ct);
    Task<OrderDto> RefreshAsync(Guid id, bool admin, CancellationToken ct);
    Task<OrderDto> CancelAsync(Guid id, CancellationToken ct);
    Task HandleWebhookAsync(string json, CancellationToken ct);
    Task ReconcileAsync(CancellationToken ct);
}
