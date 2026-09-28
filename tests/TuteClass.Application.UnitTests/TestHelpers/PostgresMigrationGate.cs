using Microsoft.EntityFrameworkCore;
using Npgsql;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Application.UnitTests.TestHelpers;

/// <summary>
/// Serializes EF migrations so two fixtures cannot create the same PostgreSQL enum at once.
/// </summary>
internal static class PostgresMigrationGate
{
    private static readonly SemaphoreSlim Lock = new(1, 1);

    public static async Task MigrateAsync(ApplicationDbContext db, CancellationToken cancellationToken = default)
    {
        await Lock.WaitAsync(cancellationToken);
        try
        {
            await db.Database.MigrateAsync(cancellationToken);
        }
        catch (PostgresException exception) when (exception.SqlState == "23505")
        {
            await db.Database.MigrateAsync(cancellationToken);
        }
        finally
        {
            Lock.Release();
        }
    }
}
