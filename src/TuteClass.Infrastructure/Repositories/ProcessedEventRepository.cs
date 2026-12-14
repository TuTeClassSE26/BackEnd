using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

public sealed class ProcessedEventRepository(ApplicationDbContext context) : IProcessedEventRepository
{
    public async Task<bool> HasBeenProcessedAsync(string eventId, CancellationToken cancellationToken = default)
    {
        return await context.ProcessedEvents
            .AnyAsync(e => e.EventId == eventId, cancellationToken);
    }

    public async Task AddAsync(ProcessedEvent processedEvent, CancellationToken cancellationToken = default)
    {
        await context.ProcessedEvents.AddAsync(processedEvent, cancellationToken);
    }

    public async Task<IReadOnlyList<ProcessedEvent>> GetByJobIdsAsync(
        IReadOnlyCollection<Guid> jobIds, CancellationToken cancellationToken = default)
    {
        if (jobIds.Count == 0) return [];
        return await context.ProcessedEvents.AsNoTracking()
            .Where(e => jobIds.Contains(e.JobId))
            .ToListAsync(cancellationToken);
    }
}
