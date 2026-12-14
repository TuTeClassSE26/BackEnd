using TuteClass.Domain.Entities.Messaging;

namespace TuteClass.Application.IRepository;

public interface IProcessedEventRepository
{
    Task<bool> HasBeenProcessedAsync(string eventId, CancellationToken cancellationToken = default);

    Task AddAsync(ProcessedEvent processedEvent, CancellationToken cancellationToken = default);

    /// <summary>Processed events recorded for any of the given AI job ids (indexed by JobId).</summary>
    Task<IReadOnlyList<ProcessedEvent>> GetByJobIdsAsync(IReadOnlyCollection<Guid> jobIds, CancellationToken cancellationToken = default);
}
