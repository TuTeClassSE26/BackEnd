using System.Globalization;
using System.Net.Mail;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Admin.Models;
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
    IDateTime clock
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
        EnsureValidPassword(newPassword);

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

    public async Task<bool> DeleteUserAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        if (currentUser.UserId == userId)
            throw new BadRequestException("Không thể tự xoá tài khoản của chính mình.");

        var user = await userRepository.GetForAdminUpdateAsync(userId, cancellationToken);
        if (user == null)
            return false;

        if (user.RoleId == RoleNames.AdminRoleId || user.Role?.RoleName == RoleNames.Admin)
            throw new BadRequestException("Không thể xoá tài khoản quản trị viên.");

        if (user.TeacherProfile != null
            && await classRepository.CountOpenClassesByTeacherAsync(user.TeacherProfile.TeacherId, cancellationToken) > 0)
        {
            throw new ConflictException(
                "Giáo viên còn lớp học đang mở. Hãy chuyển các lớp sang Hoàn thành hoặc Lưu trữ trước khi xoá.");
        }

        if (user.StudentProfile != null
            && await classRepository.GetClassCountByStudentAsync(user.StudentProfile.StudentId, cancellationToken) > 0)
        {
            throw new ConflictException(
                "Học sinh vẫn đang tham gia lớp học. Hãy xoá học sinh khỏi lớp trước khi xoá tài khoản.");
        }

        // Soft delete: history (grades, payments, chat) keeps its references, and the unique email
        // index only covers non-deleted rows, so the address can be registered again later.
        var utcNow = clock.UtcNow;
        user.IsDeleted = true;
        user.Status = nameof(UserStatus.Inactive);
        if (user.TeacherProfile != null) user.TeacherProfile.IsDeleted = true;
        if (user.StudentProfile != null) user.StudentProfile.IsDeleted = true;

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
            // Queue after any period the teacher already has, exactly like an automatic grant.
            var periods = await teacherSubscriptionRepository.GetUpcomingAsync(order.TeacherId, utcNow, cancellationToken);
            var start = periods.Select(p => p.EndsAt).Append(utcNow).Max();
            teacherSubscriptionRepository.Add(TeacherSubscription.Grant(order, start));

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
