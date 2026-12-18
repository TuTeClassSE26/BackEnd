using System.Globalization;
using System.Net.Mail;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using Microsoft.Extensions.Options;
using TuteClass.Application.Services.AiCredits;
using TuteClass.Application.Services.Auth;
using TuteClass.Application.Services.Auth.Models;
using TuteClass.Application.Services.Admin.Models;
using TuteClass.Application.Services.Subscriptions.Helpers;
using TuteClass.Domain.Entities.Subscriptions;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Admin;

public sealed class AdminService(
    IUserRepository userRepository,
    IClassRepository classRepository,
    ISubjectRepository subjectRepository,
    ISubscriptionOrderRepository subscriptionOrderRepository,
    ITeacherSubscriptionRepository teacherSubscriptionRepository,
    IAiRequestRepository aiRequestRepository,
    IPasswordHasher passwordHasher,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IDateTime clock,
    IOptions<AiCreditOptions> creditOptions,
    IAuthService authService
) : IAdminService
{
    private const int ChartMonths = 6;
    private const int MinPasswordLength = 8;
    private const int MaxPasswordLength = 128;
    private const int MaxFullNameLength = 100;
    private const int MaxEmailLength = 255;
    private const int MaxPhoneLength = 20;
    private const int MaxReviewReasonLength = 100;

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
            var pointCostUsd = await aiRequestRepository.GetTotalCostAsync(monthStart, monthEnd, cancellationToken);
            var pointCostVnd = (long)Math.Round(pointCostUsd * creditOptions.Value.UsdToVndRate, MidpointRounding.AwayFromZero);
            revenueChart.Add(new AdminRevenueChartPoint(label, revenue, pointCostVnd));

            // Cumulative totals at the end of the month = current totals minus users registered afterwards.
            var teachersAfter = registrations.Count(r => r.RoleName == RoleNames.Teacher && r.CreatedAt >= monthEnd);
            var studentsAfter = registrations.Count(r => r.RoleName == RoleNames.Student && r.CreatedAt >= monthEnd);
            userGrowthChart.Add(new AdminUserGrowthChartPoint(
                label,
                totalTeachers - teachersAfter,
                totalStudents - studentsAfter));
        }

        var monthRevenue = revenueChart[^1].RevenueVnd;

        var stats = await teacherSubscriptionRepository.GetActivePlanStatsAsync(
            now, AdminPlanFilters.ExpiringSoonDays, AdminPlanFilters.LowCreditsPercent, cancellationToken);
        var plans = new AdminPlanSummary(
            Math.Max(0, totalTeachers - stats.Monthly - stats.Yearly), stats.Monthly, stats.Yearly, stats.ExpiringSoon, stats.LowCredits,
            stats.MonthlyCreditsGranted, stats.MonthlyCreditsUsed, stats.YearlyCreditsGranted, stats.YearlyCreditsUsed);
        var monthAiCostUsd = await aiRequestRepository.GetTotalCostAsync(currentMonthStart, now.AddTicks(1), cancellationToken);
        var monthAiCostVnd = revenueChart[^1].AiCostVnd;
        var totalAiCostUsd = await aiRequestRepository.GetTotalCostAsync(
            new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc), now.AddTicks(1), cancellationToken);
        var totalAiCostVnd = (long)Math.Round(totalAiCostUsd * creditOptions.Value.UsdToVndRate, MidpointRounding.AwayFromZero);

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
            userGrowthChart,
            plans,
            monthAiCostUsd,
            monthAiCostVnd,
            totalAiCostVnd
        );
    }

    public async Task<AdminPagedResult<AdminUserDto>> GetUsersAsync(
        int page,
        int pageSize,
        string? search,
        string? role,
        string? status,
        string? plan = null,
        CancellationToken cancellationToken = default)
    {
        AdminPaging.EnsureValid(page, pageSize);
        if (!string.IsNullOrWhiteSpace(plan) && !AdminPlanFilters.Allowed.Contains(plan.Trim()))
            throw new BadRequestException("Bộ lọc gói không hợp lệ.");

        var now = clock.UtcNow;
        var (users, totalCount) = await userRepository.GetPagedUsersAsync(
            page, pageSize, search, role, status, plan?.Trim(), now, cancellationToken);

        var teacherIds = users.Where(u => u.TeacherProfile is not null).Select(u => u.TeacherProfile!.TeacherId).ToList();
        var periods = (await teacherSubscriptionRepository.GetActiveAiPeriodsAsync(teacherIds, now, cancellationToken))
            .GroupBy(p => p.TeacherId)
            .ToDictionary(g => g.Key, g => g.First());

        var dtos = users.Select(u =>
        {
            TeacherSubscription? period = null;
            if (u.TeacherProfile is not null) periods.TryGetValue(u.TeacherProfile.TeacherId, out period);
            return new AdminUserDto(
                u.UserId,
                u.FullName,
                u.Email,
                u.Phone,
                u.AvatarUrl,
                u.Role?.RoleName ?? string.Empty,
                u.Status,
                u.EmailVerified,
                u.CreatedAt,
                u.LastLoginAt,
                u.TeacherProfile is null ? null : period?.PlanCode.ToString() ?? nameof(ServicePlanCode.Free),
                period?.EndsAt,
                period?.AiCreditLimit,
                period?.AiCreditsAvailable);
        }).ToList();

        return AdminPagedResult<AdminUserDto>.Create(dtos, totalCount, page, pageSize);
    }

    public async Task<AdminRevenueReportDto> GetRevenueReportAsync(string? month, CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var start = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        if (!string.IsNullOrWhiteSpace(month))
        {
            if (!DateTime.TryParseExact(month.Trim(), "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
                || parsed.Year < 2020 || parsed > now)
                throw new BadRequestException("Tháng không hợp lệ (định dạng yyyy-MM, không ở tương lai).");
            start = new DateTime(parsed.Year, parsed.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        }

        var end = start.AddMonths(1);
        var rate = creditOptions.Value.UsdToVndRate;
        var revenue = (await subscriptionOrderRepository.GetRevenueByPlanAsync(start, end, cancellationToken))
            .ToDictionary(r => r.PlanCode);
        var costByPlan = await aiRequestRepository.GetCostByPlanAsync(start, end, cancellationToken);
        var totalCost = await aiRequestRepository.GetTotalCostAsync(start, end, cancellationToken);

        var rows = new List<AdminRevenueReportRow>();
        foreach (var code in new[] { ServicePlanCode.Monthly, ServicePlanCode.Yearly })
        {
            revenue.TryGetValue(code, out var r);
            costByPlan.TryGetValue(code, out var cost);
            rows.Add(Row(code.ToString(), r.Orders, r.RevenueVnd, cost, rate));
        }

        // Extra credit packs earn money but carry no AI cost of their own: that cost sits in the plan rows above.
        if (revenue.TryGetValue(ServicePlanCode.CreditPack, out var packs) && packs.Orders > 0)
            rows.Add(Row(nameof(ServicePlanCode.CreditPack), packs.Orders, packs.RevenueVnd, 0m, rate));

        // AI cost of teachers with no plan at that moment (old periods, admin-granted credits) and of other callers.
        var other = Math.Max(0m, totalCost - costByPlan.Values.Sum());
        if (other > 0) rows.Add(Row("Other", 0, 0, other, rate));

        return new AdminRevenueReportDto(
            start.ToString("yyyy-MM", CultureInfo.InvariantCulture),
            rate,
            rows,
            rows.Sum(x => x.RevenueVnd),
            rows.Sum(x => x.AiCostVnd),
            rows.Sum(x => x.MarginVnd));
    }

    private static AdminRevenueReportRow Row(string plan, int orders, long revenueVnd, decimal costUsd, decimal rate)
    {
        var costVnd = (long)Math.Round(costUsd * rate, MidpointRounding.AwayFromZero);
        return new AdminRevenueReportRow(plan, orders, revenueVnd, Math.Round(costUsd, 4), costVnd, revenueVnd - costVnd);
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

        var updated = await userRepository.UpdateUserStatusAsync(userId, parsed.ToString(), cancellationToken);
        if (updated && parsed == UserStatus.Banned)
        {
            // A locked user is signed out everywhere right away instead of when the session next refreshes.
            var utcNow = clock.UtcNow;
            foreach (var token in await userRepository.GetActiveRefreshTokensAsync(userId, utcNow, cancellationToken))
            {
                token.RevokedAt = utcNow;
                token.RevokedByIp = currentUser.IpAddress;
            }
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return updated;
    }

    /// <summary>
    /// Emails the user a one-time code to choose a new password themselves. An admin never sees or sets the password;
    /// the user completes the same recovery flow as "forgot password".
    /// </summary>
    public async Task<ForgotPasswordResponseDto?> SendPasswordResetAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await userRepository.GetByIdAsync(userId, cancellationToken);
        if (user == null)
            return null;

        if (user.Provider.Equals("Google", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(user.PasswordHash))
            throw new BadRequestException("Tài khoản này đăng nhập bằng Google nên không có mật khẩu để đặt lại.");

        return await authService.ForgotPasswordAsync(new ForgotPasswordInput(user.Email), cancellationToken);
    }

    public async Task<AdminUserDto> CreateUserAsync(AdminCreateUserInput input, CancellationToken cancellationToken = default)
    {
        var fullName = input.FullName?.Trim() ?? string.Empty;
        if (fullName.Length == 0 || fullName.Length > MaxFullNameLength)
            throw new BadRequestException($"Họ tên phải có từ 1 đến {MaxFullNameLength} ký tự.");

        var email = input.Email?.Trim().ToLowerInvariant() ?? string.Empty;
        if (email.Length == 0 || email.Length > MaxEmailLength || !IsValidEmail(email))
            throw new BadRequestException("Email không hợp lệ.");

        var phone = string.IsNullOrWhiteSpace(input.Phone) ? null : input.Phone.Trim();
        if (phone is { Length: > MaxPhoneLength })
            throw new BadRequestException($"Số điện thoại tối đa {MaxPhoneLength} ký tự.");

        EnsureValidPassword(input.Password);

        // Admin accounts are seeded, never created from the dashboard.
        var roleName = input.Role?.Trim();
        var isTeacher = string.Equals(roleName, RoleNames.Teacher, StringComparison.OrdinalIgnoreCase);
        var isStudent = string.Equals(roleName, RoleNames.Student, StringComparison.OrdinalIgnoreCase);
        if (!isTeacher && !isStudent)
            throw new BadRequestException("Vai trò chỉ được là Giáo viên hoặc Học sinh.");

        if (await userRepository.GetByEmailAsync(email, cancellationToken) is not null)
            throw new ConflictException("Email này đã được sử dụng.");

        var role = await userRepository.GetRoleByNameAsync(isTeacher ? RoleNames.Teacher : RoleNames.Student, cancellationToken)
            ?? throw new BadRequestException("Không tìm thấy vai trò.");

        var user = new User
        {
            RoleId = role.RoleId,
            Role = role,
            FullName = fullName,
            Email = email,
            Phone = phone,
            Provider = "Local",
            Status = nameof(UserStatus.Active),
            // The admin vouches for the address, so the account can sign in immediately.
            EmailVerified = true,
            PasswordHash = passwordHasher.Hash(input.Password),
        };

        if (isTeacher)
            user.TeacherProfile = new TeacherProfile { UserId = user.UserId };
        else
            user.StudentProfile = new StudentProfile { UserId = user.UserId };

        await userRepository.AddAsync(user, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new AdminUserDto(
            user.UserId,
            user.FullName,
            user.Email,
            user.Phone,
            user.AvatarUrl,
            role.RoleName,
            user.Status,
            user.EmailVerified,
            user.CreatedAt,
            user.LastLoginAt);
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
            o.CreatedAt,
            o.ReviewReason,
            o.Payments.Sum(payment => payment.AmountVnd)
        )).ToList();

        return AdminPagedResult<AdminSubscriptionOrderDto>.Create(dtos, totalCount, page, pageSize);
    }

    public Task<bool> ApproveSubscriptionOrderAsync(Guid orderId, CancellationToken cancellationToken = default)
        => ReviewSubscriptionOrderAsync(orderId, approve: true, cancellationToken);

    public Task<bool> RejectSubscriptionOrderAsync(Guid orderId, CancellationToken cancellationToken = default)
        => ReviewSubscriptionOrderAsync(orderId, approve: false, cancellationToken);

    private async Task<bool> ReviewSubscriptionOrderAsync(Guid orderId, bool approve, CancellationToken cancellationToken)
    {
        var snapshot = await subscriptionOrderRepository.GetAsync(orderId, cancellationToken);
        if (snapshot == null)
            return false;

        unitOfWork.ClearTrackedChanges();
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        // Same teacher row lock as the PayOS flow, so a webhook or reconciliation cannot race the review.
        await teacherSubscriptionRepository.LockTeacherAsync(snapshot.TeacherId, cancellationToken);

        var order = await subscriptionOrderRepository.GetAsync(orderId, cancellationToken);
        if (order == null)
            return false;

        if (order.Status != SubscriptionOrderStatus.NeedsReview)
            throw new ConflictException("Chỉ xử lý được đơn đang ở trạng thái cần đối soát.");

        var utcNow = clock.UtcNow;
        if (approve)
        {
            // Exactly like an automatic grant: a plan queues after the teacher's periods, a pack adds to the running one.
            if (!await SubscriptionGrant.ApplyAsync(order, teacherSubscriptionRepository, utcNow, cancellationToken))
                throw new ConflictException("Giáo viên chưa có gói đang hiệu lực để cộng điểm. Hãy từ chối đơn này hoặc cấp gói trước.");

            order.Status = SubscriptionOrderStatus.Paid;
            order.PaidAt = order.Payments.Count > 0 ? order.Payments.Max(p => p.PaidAt) : utcNow;
        }
        else
        {
            order.Status = SubscriptionOrderStatus.Rejected;
        }

        // Keep the original reason so the decision stays traceable.
        var decision = approve ? "ADMIN_APPROVED" : "ADMIN_REJECTED";
        order.ReviewReason = Truncate(
            string.IsNullOrEmpty(order.ReviewReason) ? decision : $"{decision}:{order.ReviewReason}",
            MaxReviewReasonLength);
        order.LastCheckedAt = utcNow;

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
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

    private static void EnsureValidPassword(string? password)
    {
        if (string.IsNullOrWhiteSpace(password)
            || password.Length < MinPasswordLength
            || password.Length > MaxPasswordLength)
        {
            throw new BadRequestException(
                $"Mật khẩu phải có từ {MinPasswordLength} đến {MaxPasswordLength} ký tự.");
        }
    }

    private static bool IsValidEmail(string email)
        => MailAddress.TryCreate(email, out var parsed) && parsed.Address == email;

    private static string Truncate(string value, int maxLength)
        => value.Length <= maxLength ? value : value[..maxLength];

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
