using TuteClass.Domain.Entities.Messaging;

namespace TuteClass.Application.IRepository;

public interface IOutboxRepository
{
    Task AddAsync(OutboxMessage message, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<OutboxMessage>> ClaimPendingMessagesAsync(
        Guid claimId,
        DateTime claimedAtUtc,
        DateTime claimExpiresAtUtc,
        int batchSize,
        CancellationToken cancellationToken = default);

    void Update(OutboxMessage message);
}
