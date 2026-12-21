using TuteClass.Application.Services.Admin.Models;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.IRepository;

public interface IUserRepository
{
    Task AddAsync(User user, CancellationToken cancellationToken = default);

    Task<User?> GetByIdAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<User?> GetByGoogleIdAsync(string googleId, CancellationToken cancellationToken = default);

    Task<User?> GetByIdWithProfilesAsync(
        Guid userId,
        bool asNoTracking = false,
        CancellationToken cancellationToken = default);

    Task<TeacherProfile?> GetTeacherProfileByUserIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<StudentProfile?> GetStudentProfileByUserIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<User?> GetByEmailAsync(string email, CancellationToken cancellationToken = default);

    Task<User?> GetByEmailWithRoleAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>
    /// Atomically sets <c>LastLoginAt</c> when it is currently null.
    /// Returns <c>true</c> if this caller performed the first successful login update.
    /// </summary>
    Task<bool> TryMarkFirstLoginAsync(
        Guid userId,
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    Task SetLastLoginAtAsync(
        Guid userId,
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    Task<RefreshToken?> GetRefreshTokenByHashAsync(string tokenHash, CancellationToken cancellationToken = default);

    Task AddRefreshTokenAsync(RefreshToken refreshToken, CancellationToken cancellationToken = default);

    Task<bool> TryRotateRefreshTokenAsync(
        Guid currentRefreshTokenId,
        DateTime utcNow,
        string? revokedByIp,
        string replacementTokenHash,
        RefreshToken replacementToken,
        CancellationToken cancellationToken = default);

    Task<Role?> GetRoleByNameAsync(string roleName, CancellationToken cancellationToken = default);

    Task<Role?> GetRoleByIdAsync(int roleId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RefreshToken>> GetActiveRefreshTokensAsync(
        Guid userId,
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    Task<RefreshToken?> GetRefreshTokenByIdAsync(
        Guid refreshTokenId,
        CancellationToken cancellationToken = default);

    Task<(IReadOnlyList<User> Users, int TotalCount)> GetPagedUsersAsync(
        int page,
        int pageSize,
        string? search,
        string? roleName,
        string? status,
        string? plan = null,
        DateTime? now = null,
        CancellationToken cancellationToken = default);

    Task<AdminUserStatsDto> GetAdminUserStatsAsync(DateTime now, string? roleName = null, CancellationToken cancellationToken = default);

    /// <summary>Tracked user with role and both profiles, for admin mutations.</summary>
    Task<User?> GetForAdminUpdateAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Status and soft-delete flag only, untracked; null when the user does not exist.</summary>
    Task<(string Status, bool IsDeleted)?> GetAccessStateAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<bool> UpdateUserStatusAsync(
        Guid userId,
        string status,
        CancellationToken cancellationToken = default);

    Task<(int TotalUsers, int TotalTeachers, int TotalStudents, int ActiveUsers)> GetUserStatsAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Role name and creation time of every user created on or after <paramref name="sinceUtc"/>.
    /// </summary>
    Task<IReadOnlyList<(string RoleName, DateTime CreatedAt)>> GetRegistrationsSinceAsync(
        DateTime sinceUtc,
        CancellationToken cancellationToken = default);
}
