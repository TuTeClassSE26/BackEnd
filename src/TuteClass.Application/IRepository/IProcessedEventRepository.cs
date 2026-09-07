using TuteClass.Domain.Entities.Messaging;

namespace TuteClass.Application.IRepository;

public interface IProcessedEventRepository
{
    Task<bool> HasBeenProcessedAsync(string eventId, CancellationToken cancellationToken = default);

    Task AddAsync(ProcessedEvent processedEvent, CancellationToken cancellationToken = default);
}
