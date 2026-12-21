using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;

namespace TuteClass.Infrastructure.Identity;

/// <summary>
/// In-memory <see cref="IUserAccessCache"/>. Entries live for <see cref="Ttl"/> so a status changed by another
/// backend instance is still picked up quickly; a change made through this instance invalidates the entry at once.
/// </summary>
public sealed class UserAccessCache(IMemoryCache cache, IServiceScopeFactory scopeFactory) : IUserAccessCache
{
    public static readonly TimeSpan Ttl = TimeSpan.FromSeconds(30);

    private static string Key(Guid userId) => $"user-access:{userId:N}";

    public async Task<AccountAccessState?> GetAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        if (cache.TryGetValue(Key(userId), out AccountAccessState? cached))
            return cached;

        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
        var row = await users.GetAccessStateAsync(userId, cancellationToken);
        var state = row is null ? null : new AccountAccessState(row.Value.Status, row.Value.IsDeleted);

        // A missing user is cached too, so a deleted account's leftover token does not hit the database every request.
        cache.Set(Key(userId), state, Ttl);
        return state;
    }

    public void Invalidate(Guid userId) => cache.Remove(Key(userId));
}
