using System.Globalization;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Admin.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Admin;

public sealed class AdminService(
    IUserRepository userRepository,
    IClassRepository classRepository,
    ISubjectRepository subjectRepository,
    ISubscriptionOrderRepository subscriptionOrderRepository,
    IAiRequestRepository aiRequestRepository,
    IPasswordHasher passwordHasher,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IDateTime clock
) : IAdminService
{
    private const int ChartMonths = 6;
    private const int MinPasswordLength = 8;
    private const int MaxPasswordLength = 128;

    public async Task<AdminOverviewDto> GetOverviewAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var currentMonthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var chartStart = currentMonthStart.AddMonths(-(ChartMonths - 1));

        var (totalUsers, totalTeachers, totalStudents, activeUsers) =
            await userRepository.GetUserStatsAsync(cancellationToken);
        var registrations = await userRepository.GetRegistrationsSinceAsync(chartStart, cancellationToken);

        var (totalClasses, activeClasses) = await classRepository.GetClassStatsAsync(cancellationToken);

        var (totalRevenue, paidOrders) =
            await subscriptionOrderRepository.GetRevenueStatsAsync(chartStart, cancellationToken);

        var totalAiRequests = await aiRequestRepository.GetTotalAiRequestsCountAsync(cancellationToken);

        var pendingRequestsCount = await subjectRepository.CountSubjectRequestsAsync(
            nameof(SubjectRequestStatus.Pending), cancellationToken);

        var revenueChart = new List<AdminRevenueChartPoint>(ChartMonths);
        var userGrowthChart = new List<AdminUserGrowthChartPoint>(ChartMonths);

        for (var i = 0; i < ChartMonths; i++)
        {
            var monthStart = chartStart.AddMonths(i);
            var monthEnd = monthStart.AddMonths(1);
            var label = monthStart.ToString("MM/yyyy", CultureInfo.InvariantCulture);

            var revenue = paidOrders
                .Where(o => (o.PaidAt ?? o.CreatedAt) >= monthStart && (o.PaidAt ?? o.CreatedAt) < monthEnd)
                .Sum(o => (long)o.AmountVnd);
            revenueChart.Add(new AdminRevenueChartPoint(label, revenue));

            // Cumulative totals at the end of the month = current totals minus users registered afterwards.
            var teachersAfter = registrations.Count(r => r.RoleName == RoleNames.Teacher && r.CreatedAt >= monthEnd);
            var studentsAfter = registrations.Count(r => r.RoleName == RoleNames.Student && r.CreatedAt >= monthEnd);
            userGrowthChart.Add(new AdminUserGrowthChartPoint(
                label,
                totalTeachers - teachersAfter,
                totalStudents - studentsAfter));
        }

        var monthRevenue = revenueChart[^1].RevenueVnd;

        return new AdminOverviewDto(
            totalUsers,
            totalTeachers,
            totalStudents,
            activeUsers,
            totalClasses,
            activeClasses,
            totalRevenue,
            monthRevenue,
            totalAiRequests,
            pendingRequestsCount,
            revenueChart,
            userGrowthChart
        );
    }

    public async Task<AdminPagedResult<AdminUserDto>> GetUsersAsync(
        int page,
        int pageSize,
        string? search,
        string? role,
        string? status,
        CancellationToken cancellationToken = default)
    {
        AdminPaging.EnsureValid(page, pageSize);

        var (users, totalCount) = await userRepository.GetPagedUsersAsync(page, pageSize, search, role, status, cancellationToken);

        var dtos = users.Select(u => new AdminUserDto(
            u.UserId,
            u.FullName,
            u.Email,
            u.Phone,
            u.AvatarUrl,
            u.Role?.RoleName ?? string.Empty,
            u.Status,
            u.EmailVerified,
            u.CreatedAt,
            u.LastLoginAt
        )).ToList();

        return AdminPagedResult<AdminUserDto>.Create(dtos, totalCount, page, pageSize);
    }

    public async Task<AdminUserDetailDto?> GetUserDetailAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: true, cancellationToken);
        if (user == null)
            return null;

        int? totalClassesTaught = null;
        int? totalClassesEnrolled = null;

        if (user.TeacherProfile != null)
            totalClassesTaught = await classRepository.GetClassCountByTeacherAsync(user.TeacherProfile.TeacherId, cancellationToken);

        if (user.StudentProfile != null)
            totalClassesEnrolled = await classRepository.GetClassCountByStudentAsync(user.StudentProfile.StudentId, cancellationToken);

        return new AdminUserDetailDto(
            user.UserId,
            user.FullName,
            user.Email,
            user.Phone,
            user.AvatarUrl,
            user.Role?.RoleName ?? string.Empty,
            user.Status,
            user.EmailVerified,
            user.CreatedAt,
            user.LastLoginAt,
            user.TeacherProfile?.BankName,
            user.TeacherProfile?.BankAccountNumber,
            user.TeacherProfile?.BankAccountHolderName,
            totalClassesTaught,
            user.StudentProfile?.SchoolName,
            user.StudentProfile?.ParentName,
            user.StudentProfile?.ParentPhone,
            totalClassesEnrolled
        );
    }

    public async Task<bool> UpdateUserStatusAsync(Guid userId, string status, CancellationToken cancellationToken = default)
    {
        var parsed = ParseEnum<UserStatus>(status, "Trạng thái người dùng không hợp lệ.");

        if (currentUser.UserId == userId)
            throw new BadRequestException("Không thể tự thay đổi trạng thái tài khoản của chính mình.");

        return await userRepository.UpdateUserStatusAsync(userId, parsed.ToString(), cancellationToken);
    }

    public async Task<bool> ResetUserPasswordAsync(Guid userId, string newPassword, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(newPassword)
            || newPassword.Length < MinPasswordLength
            || newPassword.Length > MaxPasswordLength)
        {
            throw new BadRequestException(
                $"Mật khẩu mới phải có từ {MinPasswordLength} đến {MaxPasswordLength} ký tự.");
        }

        var user = await userRepository.GetByIdAsync(userId, cancellationToken);
        if (user == null)
            return false;

        var utcNow = clock.UtcNow;
        user.PasswordHash = passwordHasher.Hash(newPassword);
        user.UpdatedAt = utcNow;

        // Sign the user out everywhere so the old password's sessions cannot keep refreshing.
        var activeTokens = await userRepository.GetActiveRefreshTokensAsync(userId, utcNow, cancellationToken);
        foreach (var token in activeTokens)
        {
            token.RevokedAt = utcNow;
            token.RevokedByIp = currentUser.IpAddress;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<AdminPagedResult<AdminClassDto>> GetClassesAsync(
        int page,
        int pageSize,
        string? search,
        string? status,
        CancellationToken cancellationToken = default)
    {
        AdminPaging.EnsureValid(page, pageSize);

        var (classes, totalCount) = await classRepository.GetAdminPagedClassesAsync(page, pageSize, search, status, cancellationToken);

        var dtos = classes.Select(c => new AdminClassDto(
            c.ClassId,
            c.ClassName,
            c.GradeLevel,
            c.TeacherId,
            c.Teacher?.User?.FullName ?? "N/A",
            c.Teacher?.User?.Email ?? "N/A",
            c.SubjectId,
            c.Subject?.SubjectName,
            c.FeeAmount,
            c.FeeType,
            c.Status,
            c.ClassStudents?.Count ?? 0,
            c.CreatedAt
        )).ToList();

        return AdminPagedResult<AdminClassDto>.Create(dtos, totalCount, page, pageSize);
    }

    public async Task<bool> UpdateClassStatusAsync(Guid classId, string status, CancellationToken cancellationToken = default)
    {
        var parsed = ParseEnum<ClassStatus>(status, "Trạng thái lớp học không hợp lệ.");
        return await classRepository.UpdateClassStatusAsync(classId, parsed.ToString(), cancellationToken);
    }

    public async Task<AdminPagedResult<AdminSubscriptionOrderDto>> GetSubscriptionOrdersAsync(
        int page,
        int pageSize,
        string? status,
        string? search,
        CancellationToken cancellationToken = default)
    {
        AdminPaging.EnsureValid(page, pageSize);

        var (orders, totalCount) = await subscriptionOrderRepository.GetAdminPagedOrdersAsync(
            page, pageSize, status, search, cancellationToken);

        var dtos = orders.Select(o => new AdminSubscriptionOrderDto(
            o.SubscriptionOrderId,
            o.TeacherId,
            o.Teacher?.User?.FullName ?? "N/A",
            o.Teacher?.User?.Email ?? "N/A",
            o.Plan?.Name ?? o.PlanCode.ToString(),
            o.PlanCode.ToString(),
            o.AmountVnd,
            o.DurationMonths,
            o.AllowsAi,
            o.Status.ToString(),
            o.OrderCode,
            o.PaidAt,
            o.ExpiresAt,
            o.CreatedAt
        )).ToList();

        return AdminPagedResult<AdminSubscriptionOrderDto>.Create(dtos, totalCount, page, pageSize);
    }

    public async Task<AdminPagedResult<AdminAiRequestDto>> GetAiRequestsAsync(
        int page,
        int pageSize,
        string? search,
        CancellationToken cancellationToken = default)
    {
        AdminPaging.EnsureValid(page, pageSize);

        var (requests, totalCount) = await aiRequestRepository.GetAdminPagedRequestsAsync(
            page, pageSize, search, cancellationToken);

        var dtos = requests.Select(r => new AdminAiRequestDto(
            r.AIRequestId,
            r.UserId,
            r.User?.FullName ?? "N/A",
            r.User?.Email ?? "N/A",
            r.FeatureType,
            r.TokenUsed,
            r.Cost,
            r.CreatedAt
        )).ToList();

        return AdminPagedResult<AdminAiRequestDto>.Create(dtos, totalCount, page, pageSize);
    }

    private static TEnum ParseEnum<TEnum>(string? value, string errorMessage)
        where TEnum : struct, Enum
    {
        if (string.IsNullOrWhiteSpace(value)
            || int.TryParse(value, out _)
            || !Enum.TryParse<TEnum>(value.Trim(), ignoreCase: true, out var parsed))
        {
            throw new BadRequestException(errorMessage);
        }

        return parsed;
    }
}
