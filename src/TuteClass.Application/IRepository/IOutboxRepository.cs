using TuteClass.Domain.Entities.Messaging;

namespace TuteClass.Application.IRepository;

public interface IOutboxRepository
{
    Task AddAsync(OutboxMessage message, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<OutboxMessage>> GetPendingMessagesAsync(
        int batchSize = 20,
        CancellationToken cancellationToken = default);

    Task UpdateAsync(OutboxMessage message, CancellationToken cancellationToken = default);
}
