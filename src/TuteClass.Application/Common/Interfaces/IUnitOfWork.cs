namespace TuteClass.Application.Common.Interfaces;

/// <summary>
/// Persistence unit of work. No EF types — Infrastructure implements via DbContext.
/// </summary>
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    Task ExecuteInTransactionAsync(
        Func<CancellationToken, Task> operation,
        CancellationToken cancellationToken = default);
}
