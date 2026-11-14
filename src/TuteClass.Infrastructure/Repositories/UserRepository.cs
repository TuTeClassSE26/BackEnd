using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Entities.Users;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

public sealed class UserRepository(ApplicationDbContext context) : IUserRepository
{
    public async Task AddAsync(User user, CancellationToken cancellationToken = default)
    {
        await context.Users.AddAsync(user, cancellationToken);
    }

    public async Task<User?> GetByIdAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        return await context.Users
            .FirstOrDefaultAsync(u => u.UserId == userId, cancellationToken);
    }

    public async Task<User?> GetByEmailAsync(string email, CancellationToken cancellationToken = default)
    {
        var normalizedEmail = email.Trim().ToLowerInvariant();

        return await context.Users
            .FirstOrDefaultAsync(u => u.Email.ToLower() == normalizedEmail, cancellationToken);
    }

    public async Task<User?> GetByGoogleIdAsync(string googleId, CancellationToken cancellationToken = default)
    {
        return await context.Users
            .FirstOrDefaultAsync(u => u.GoogleId == googleId, cancellationToken);
    }

    public async Task<bool> TryMarkFirstLoginAsync(
        Guid userId,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        var affected = await context.Users
            .Where(u => u.UserId == userId && u.LastLoginAt == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(u => u.LastLoginAt, utcNow),
                cancellationToken);

        return affected == 1;
    }

    public async Task SetLastLoginAtAsync(
        Guid userId,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        await context.Users
            .Where(u => u.UserId == userId)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(u => u.LastLoginAt, utcNow),
                cancellationToken);
    }

    public async Task<User?> GetByIdWithProfilesAsync(
        Guid userId,
        bool asNoTracking = false,
        CancellationToken cancellationToken = default)
    {
        // One-to-one Include drops TeacherProfile and StudentProfile when both ends
        // have a soft-delete filter. Load those rows with the same queries that work.
        IQueryable<User> users = context.Users.Include(u => u.Role);
        IQueryable<TeacherProfile> teachers = context.TeacherProfiles;
        IQueryable<StudentProfile> students = context.StudentProfiles;

        if (asNoTracking)
        {
            users = users.AsNoTracking();
            teachers = teachers.AsNoTracking();
            students = students.AsNoTracking();
        }

        var user = await users.FirstOrDefaultAsync(u => u.UserId == userId, cancellationToken);
        if (user is null)
        {
            return null;
        }

        user.TeacherProfile = await teachers.FirstOrDefaultAsync(profile => profile.UserId == userId, cancellationToken);
        user.StudentProfile = await students.FirstOrDefaultAsync(profile => profile.UserId == userId, cancellationToken);
        return user;
    }

    public async Task<TeacherProfile?> GetTeacherProfileByUserIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return await context.TeacherProfiles
            .Include(tp => tp.User)
            .ThenInclude(u => u.Role)
            .FirstOrDefaultAsync(tp => tp.UserId == userId, cancellationToken);
    }

    public async Task<StudentProfile?> GetStudentProfileByUserIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return await context.StudentProfiles
            .Include(sp => sp.User)
            .ThenInclude(u => u.Role)
            .FirstOrDefaultAsync(sp => sp.UserId == userId, cancellationToken);
    }

    public async Task<User?> GetByEmailWithRoleAsync(string email, CancellationToken cancellationToken = default)
    {
        var normalizedEmail = email.Trim().ToLowerInvariant();

        return await context.Users
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.Email.ToLower() == normalizedEmail, cancellationToken);
    }

    public async Task<RefreshToken?> GetRefreshTokenByHashAsync(string tokenHash, CancellationToken cancellationToken = default)
    {
        return await context.RefreshTokens
            .Include(r => r.User)
            .ThenInclude(u => u.Role)
            .FirstOrDefaultAsync(r => r.TokenHash == tokenHash, cancellationToken);
    }

    public async Task AddRefreshTokenAsync(RefreshToken refreshToken, CancellationToken cancellationToken = default)
    {
        await context.RefreshTokens.AddAsync(refreshToken, cancellationToken);
    }

    public async Task<bool> TryRotateRefreshTokenAsync(
        Guid currentRefreshTokenId,
        DateTime utcNow,
        string? revokedByIp,
        string replacementTokenHash,
        RefreshToken replacementToken,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var affectedRows = await context.RefreshTokens
                .Where(token =>
                    token.RefreshTokenId == currentRefreshTokenId &&
                    token.RevokedAt == null &&
                    token.ExpiresAt > utcNow)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(token => token.RevokedAt, utcNow)
                    .SetProperty(token => token.RevokedByIp, revokedByIp)
                    .SetProperty(token => token.ReplacedByTokenHash, replacementTokenHash)
                    .SetProperty(token => token.UpdatedAt, utcNow),
                    cancellationToken);

            if (affectedRows != 1)
            {
                await transaction.RollbackAsync(cancellationToken);
                return false;
            }

            await context.RefreshTokens.AddAsync(replacementToken, cancellationToken);
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return true;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<Role?> GetRoleByNameAsync(string roleName, CancellationToken cancellationToken = default)
    {
        var normalized = roleName.Trim().ToLowerInvariant();
        return await context.Roles
            .FirstOrDefaultAsync(r => r.RoleName.ToLower() == normalized, cancellationToken);
    }

    public async Task<Role?> GetRoleByIdAsync(int roleId, CancellationToken cancellationToken = default)
    {
        return await context.Roles
            .FirstOrDefaultAsync(r => r.RoleId == roleId, cancellationToken);
    }

    public async Task<IReadOnlyList<RefreshToken>> GetActiveRefreshTokensAsync(
        Guid userId,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        return await context.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null && t.ExpiresAt > utcNow)
            .OrderByDescending(t => t.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<RefreshToken?> GetRefreshTokenByIdAsync(
        Guid refreshTokenId,
        CancellationToken cancellationToken = default)
    {
        return await context.RefreshTokens
            .FirstOrDefaultAsync(t => t.RefreshTokenId == refreshTokenId, cancellationToken);
    }
}
