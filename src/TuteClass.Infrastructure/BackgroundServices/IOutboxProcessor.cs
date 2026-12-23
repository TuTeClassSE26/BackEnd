namespace TuteClass.Infrastructure.BackgroundServices;

public interface IOutboxProcessor
{
    Task<int> ProcessBatchAsync(CancellationToken cancellationToken = default);
}
