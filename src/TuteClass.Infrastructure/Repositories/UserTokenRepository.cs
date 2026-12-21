using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Entities.Users;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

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

    public async Task<bool> TryResetPasswordAsync(
        Guid userTokenId,
        string tokenHash,
        string newPasswordHash,
        DateTime utcNow,
        string? revokedByIp,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var target = await context.UserTokens
                .Where(token =>
                    token.UserTokenId == userTokenId &&
                    token.TokenHash == tokenHash &&
                    token.TokenType == UserTokenTypes.PasswordReset &&
                    token.UsedAt == null &&
                    token.RevokedAt == null &&
                    token.ExpiresAt > utcNow)
                .Select(token => new
                {
                    token.UserId,
                    token.User.Provider,
                    token.User.PasswordHash
                })
                .SingleOrDefaultAsync(cancellationToken);

            var isGoogleOnlyAccount = target is not null &&
                target.Provider.Equals("Google", StringComparison.OrdinalIgnoreCase) &&
                string.IsNullOrEmpty(target.PasswordHash);

            if (target is null || isGoogleOnlyAccount)
            {
                await transaction.RollbackAsync(cancellationToken);
                return false;
            }

            var consumedRows = await context.UserTokens
                .Where(token =>
                    token.UserTokenId == userTokenId &&
                    token.TokenHash == tokenHash &&
                    token.TokenType == UserTokenTypes.PasswordReset &&
                    token.UsedAt == null &&
                    token.RevokedAt == null &&
                    token.ExpiresAt > utcNow)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(token => token.UsedAt, utcNow)
                    .SetProperty(token => token.UpdatedAt, utcNow),
                    cancellationToken);

            if (consumedRows != 1)
            {
                await transaction.RollbackAsync(cancellationToken);
                return false;
            }

            var updatedUsers = await context.Users
                .Where(user => user.UserId == target.UserId)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(user => user.PasswordHash, newPasswordHash)
                    .SetProperty(user => user.PasswordChangeSuggested, false)
                    .SetProperty(user => user.UpdatedAt, utcNow),
                    cancellationToken);

            if (updatedUsers != 1)
            {
                throw new InvalidOperationException("Password reset target user no longer exists.");
            }

            await context.RefreshTokens
                .Where(token =>
                    token.UserId == target.UserId &&
                    token.RevokedAt == null &&
                    token.ExpiresAt > utcNow)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(token => token.RevokedAt, utcNow)
                    .SetProperty(token => token.RevokedByIp, revokedByIp)
                    .SetProperty(token => token.UpdatedAt, utcNow),
                    cancellationToken);

            await transaction.CommitAsync(cancellationToken);
            return true;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }
}
