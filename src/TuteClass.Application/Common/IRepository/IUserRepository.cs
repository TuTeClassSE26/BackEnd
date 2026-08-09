using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.Common.IRepository;

public interface IUserRepository
{
    Task<User?> GetByIdAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<User?> GetByIdWithProfilesAsync(
        Guid userId,
        bool asNoTracking = false,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RefreshToken>> GetActiveRefreshTokensAsync(
        Guid userId,
        DateTime utcNow,
        CancellationToken cancellationToken = default);
}
