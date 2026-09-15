using TuteClass.Domain.Entities.Notifications;

namespace TuteClass.Application.IRepository;

public interface INotificationOutboxRepository
{
    Task AddAsync(NotificationOutbox entity, CancellationToken cancellationToken = default);

    Task<bool> OperationKeyExistsAsync(string operationKey, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<NotificationOutbox>> ClaimDueAsync(
        Guid claimId,
        DateTime utcNow,
        DateTime leaseExpiresAt,
        int batchSize,
        CancellationToken cancellationToken = default);

    Task<NotificationOutbox?> GetOwnedAsync(
        Guid notificationOutboxId,
        Guid claimId,
        CancellationToken cancellationToken = default);
}
