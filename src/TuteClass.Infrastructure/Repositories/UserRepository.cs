using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Admin.Models;
using TuteClass.Domain.Entities.Subscriptions;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;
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

    public async Task<(IReadOnlyList<User> Users, int TotalCount)> GetPagedUsersAsync(
        int page,
        int pageSize,
        string? search,
        string? roleName,
        string? status,
        string? plan = null,
        DateTime? now = null,
        CancellationToken cancellationToken = default)
    {
        IQueryable<User> query = context.Users
            .Include(u => u.Role)
            .Include(u => u.TeacherProfile)
            .Include(u => u.StudentProfile);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLower();
            query = query.Where(u =>
                u.FullName.ToLower().Contains(s) ||
                u.Email.ToLower().Contains(s) ||
                (u.Phone != null && u.Phone.Contains(s)));
        }

        if (!string.IsNullOrWhiteSpace(roleName))
        {
            var r = roleName.Trim().ToLower();
            query = query.Where(u => u.Role.RoleName.ToLower() == r);
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            var st = status.Trim().ToLower();
            query = st == "unverified"
                ? query.Where(u => !u.EmailVerified)
                : query.Where(u => u.Status.ToLower() == st);
        }

        query = ApplyPlanFilter(query, plan, now ?? DateTime.UtcNow);

        var totalCount = await query.CountAsync(cancellationToken);

        var users = await query
            .OrderByDescending(u => u.CreatedAt)
            .ThenBy(u => u.UserId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (users, totalCount);
    }

    private const int StatsTrendDays = 14;
    private const int StatsRecentMembers = 3;

    public async Task<AdminUserStatsDto> GetAdminUserStatsAsync(DateTime now, string? roleName = null, CancellationToken cancellationToken = default)
    {
        var weekAgo = now.AddDays(-7);
        var trendStart = now.Date.AddDays(-(StatsTrendDays - 1));

        var users = context.Users.AsNoTracking();
        // The status chips follow the role filter; the role tiles always show the whole directory.
        var chipScope = string.IsNullOrWhiteSpace(roleName)
            ? users
            : users.Where(u => u.Role.RoleName.ToLower() == roleName.ToLower());
        var unverified = await chipScope.CountAsync(u => !u.EmailVerified, cancellationToken);
        var banned = await chipScope.CountAsync(u => u.Status == nameof(UserStatus.Banned), cancellationToken);

        async Task<AdminRoleStatDto> ForRole(string roleName)
        {
            var roleUsers = users.Where(u => u.Role.RoleName == roleName);
            var count = await roleUsers.CountAsync(cancellationToken);
            var newThisWeek = await roleUsers.CountAsync(u => u.CreatedAt >= weekAgo, cancellationToken);
            var recentDates = await roleUsers
                .Where(u => u.CreatedAt >= trendStart)
                .Select(u => u.CreatedAt)
                .ToListAsync(cancellationToken);
            var recent = await roleUsers
                .OrderByDescending(u => u.CreatedAt)
                .Select(u => u.FullName)
                .Take(StatsRecentMembers)
                .ToListAsync(cancellationToken);

            // Cumulative headcount at the end of each of the last days.
            var trend = new List<int>(StatsTrendDays);
            for (var i = 0; i < StatsTrendDays; i++)
            {
                var dayEnd = trendStart.AddDays(i + 1);
                trend.Add(count - recentDates.Count(d => d >= dayEnd));
            }

            return new AdminRoleStatDto(count, newThisWeek, trend, recent);
        }

        var teachers = await ForRole(RoleNames.Teacher);
        var students = await ForRole(RoleNames.Student);
        return new AdminUserStatsDto(teachers, students, unverified, banned);
    }

    // Reuses the per-profile loading above: a one-to-one Include returns no profile under the soft-delete filter.
    public Task<User?> GetForAdminUpdateAsync(Guid userId, CancellationToken cancellationToken = default)
        => GetByIdWithProfilesAsync(userId, asNoTracking: false, cancellationToken);

    public async Task<(string Status, bool IsDeleted)?> GetAccessStateAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var row = await context.Users
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(u => u.UserId == userId)
            .Select(u => new { u.Status, u.IsDeleted })
            .FirstOrDefaultAsync(cancellationToken);

        return row is null ? null : (row.Status, row.IsDeleted);
    }

    public async Task<bool> UpdateUserStatusAsync(
        Guid userId,
        string status,
        CancellationToken cancellationToken = default)
    {
        var user = await context.Users.FirstOrDefaultAsync(u => u.UserId == userId, cancellationToken);
        if (user == null)
            return false;

        user.Status = status;
        await context.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>
    /// Teacher-only plan filter: Free, Monthly, Yearly, ExpiringSoon (ends within 7 days) or
    /// LowCredits (under 20% of the period's credits left). Unknown values are ignored.
    /// </summary>
    private IQueryable<User> ApplyPlanFilter(IQueryable<User> query, string? plan, DateTime now)
    {
        if (string.IsNullOrWhiteSpace(plan)) return query;

        var active = context.Set<TeacherSubscription>()
            .Where(s => s.AllowsAi && s.StartsAt <= now && s.EndsAt > now);
        var soon = now.AddDays(AdminPlanFilters.ExpiringSoonDays);

        return plan.Trim().ToLowerInvariant() switch
        {
            "free" => query.Where(u => u.TeacherProfile != null
                && !active.Any(s => s.TeacherId == u.TeacherProfile.TeacherId)),
            "monthly" => query.Where(u => u.TeacherProfile != null
                && active.Any(s => s.TeacherId == u.TeacherProfile.TeacherId && s.PlanCode == ServicePlanCode.Monthly)),
            "yearly" => query.Where(u => u.TeacherProfile != null
                && active.Any(s => s.TeacherId == u.TeacherProfile.TeacherId && s.PlanCode == ServicePlanCode.Yearly)),
            "expiringsoon" => query.Where(u => u.TeacherProfile != null
                && active.Any(s => s.TeacherId == u.TeacherProfile.TeacherId && s.EndsAt <= soon)),
            "lowcredits" => query.Where(u => u.TeacherProfile != null
                && active.Any(s => s.TeacherId == u.TeacherProfile.TeacherId
                    && (s.AiCreditLimit - s.AiCreditsUsed - s.AiCreditsReserved) * 100 < s.AiCreditLimit * AdminPlanFilters.LowCreditsPercent)),
            _ => query,
        };
    }

    public async Task<(int TotalUsers, int TotalTeachers, int TotalStudents, int ActiveUsers)> GetUserStatsAsync(
        CancellationToken cancellationToken = default)
    {
        var totalUsers = await context.Users.CountAsync(cancellationToken);
        var totalTeachers = await context.Users.CountAsync(u => u.Role.RoleName == RoleNames.Teacher, cancellationToken);
        var totalStudents = await context.Users.CountAsync(u => u.Role.RoleName == RoleNames.Student, cancellationToken);
        var activeUsers = await context.Users.CountAsync(u => u.Status == nameof(UserStatus.Active), cancellationToken);

        return (totalUsers, totalTeachers, totalStudents, activeUsers);
    }

    public async Task<IReadOnlyList<(string RoleName, DateTime CreatedAt)>> GetRegistrationsSinceAsync(
        DateTime sinceUtc,
        CancellationToken cancellationToken = default)
    {
        var rows = await context.Users
            .AsNoTracking()
            .Where(u => u.CreatedAt >= sinceUtc)
            .Select(u => new { u.Role.RoleName, u.CreatedAt })
            .ToListAsync(cancellationToken);

        return rows.Select(r => (r.RoleName, r.CreatedAt)).ToList();
    }
}
