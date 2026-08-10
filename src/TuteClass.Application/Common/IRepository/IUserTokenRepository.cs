using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.Common.IRepository;

public interface IUserTokenRepository
{
    Task AddAsync(UserToken token, CancellationToken cancellationToken = default);

    Task<UserToken?> GetActiveByHashAsync(
        string tokenHash,
        string tokenType,
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<UserToken>> GetActiveTokensAsync(
        Guid userId,
        string tokenType,
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    Task RevokeActiveTokensAsync(
        Guid userId,
        string tokenType,
        DateTime utcNow,
        CancellationToken cancellationToken = default);
}
