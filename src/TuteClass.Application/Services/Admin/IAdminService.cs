using TuteClass.Application.Services.Admin.Models;
using TuteClass.Application.Services.Auth.Models;

namespace TuteClass.Application.Services.Admin;

public interface IAdminService
{
    Task<AdminOverviewDto> GetOverviewAsync(CancellationToken cancellationToken = default);

    Task<AdminPagedResult<AdminUserDto>> GetUsersAsync(
        int page,
        int pageSize,
        string? search,
        string? role,
        string? status,
        string? plan = null,
        CancellationToken cancellationToken = default);

    Task<AdminUserStatsDto> GetUserStatsAsync(string? role = null, CancellationToken cancellationToken = default);

    /// <summary>Paid revenue of <paramref name="month"/> (yyyy-MM, default: this month) per plan, against AI cost.</summary>
    Task<AdminRevenueReportDto> GetRevenueReportAsync(string? month, CancellationToken cancellationToken = default);

    Task<AdminUserDetailDto?> GetUserDetailAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<bool> UpdateUserStatusAsync(Guid userId, string status, CancellationToken cancellationToken = default);

    Task<ForgotPasswordResponseDto?> SendPasswordResetAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<AdminUserDto> CreateUserAsync(AdminCreateUserInput input, CancellationToken cancellationToken = default);

    Task<AdminPagedResult<AdminClassDto>> GetClassesAsync(
        int page,
        int pageSize,
        string? search,
        string? status,
        int? year = null,
        int? month = null,
        string? subject = null,
        CancellationToken cancellationToken = default);

    /// <summary>Số lớp mở/hoàn thành/huỷ theo từng tháng của <paramref name="year"/> (mặc định: năm nay), kèm năm trước, môn và khối.</summary>
    Task<AdminClassStatsDto> GetClassStatsAsync(int? year, CancellationToken cancellationToken = default);

    Task<bool> UpdateClassStatusAsync(Guid classId, string status, string? reason = null, CancellationToken cancellationToken = default);

    Task<AdminPagedResult<AdminSubscriptionOrderDto>> GetSubscriptionOrdersAsync(
        int page,
        int pageSize,
        string? status,
        string? search,
        CancellationToken cancellationToken = default);

    /// <summary>Grants the subscription for a NeedsReview order after the admin verified the payment.</summary>
    Task<bool> ApproveSubscriptionOrderAsync(Guid orderId, CancellationToken cancellationToken = default);

    /// <summary>Closes a NeedsReview order without granting a subscription (refund is handled outside the system).</summary>
    Task<bool> RejectSubscriptionOrderAsync(Guid orderId, CancellationToken cancellationToken = default);

    Task<AdminPagedResult<AdminAiRequestDto>> GetAiRequestsAsync(
        int page,
        int pageSize,
        string? search,
        CancellationToken cancellationToken = default);
}

