using Microsoft.EntityFrameworkCore;
using TuteClass.Application.Common.IRepository;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Infrastructure.Persistence.Repositories;

public sealed class UserTokenRepository(ApplicationDbContext context) : IUserTokenRepository
{
    public async Task AddAsync(UserToken token, CancellationToken cancellationToken = default)
    {
        await context.UserTokens.AddAsync(token, cancellationToken);
    }

    public async Task<UserToken?> GetActiveByHashAsync(
        string tokenHash,
        string tokenType,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        return await context.UserTokens
            .Include(t => t.User)
            .FirstOrDefaultAsync(
                t => t.TokenHash == tokenHash
                     && t.TokenType == tokenType
                     && t.UsedAt == null
                     && t.RevokedAt == null
                     && t.ExpiresAt > utcNow,
                cancellationToken);
    }

    public async Task<IReadOnlyList<UserToken>> GetActiveTokensAsync(
        Guid userId,
        string tokenType,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        return await context.UserTokens
            .Where(t => t.UserId == userId
                        && t.TokenType == tokenType
                        && t.UsedAt == null
                        && t.RevokedAt == null
                        && t.ExpiresAt > utcNow)
            .ToListAsync(cancellationToken);
    }

    public async Task RevokeActiveTokensAsync(
        Guid userId,
        string tokenType,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        var activeTokens = await GetActiveTokensAsync(userId, tokenType, utcNow, cancellationToken);

        foreach (var token in activeTokens)
        {
            token.RevokedAt = utcNow;
        }
    }
}
