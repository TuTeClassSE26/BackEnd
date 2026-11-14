using TuteClass.Application.Services.Admin.Models;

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
        CancellationToken cancellationToken = default);

    Task<AdminUserDetailDto?> GetUserDetailAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<bool> UpdateUserStatusAsync(Guid userId, string status, CancellationToken cancellationToken = default);

    Task<bool> ResetUserPasswordAsync(Guid userId, string newPassword, CancellationToken cancellationToken = default);

    Task<AdminPagedResult<AdminClassDto>> GetClassesAsync(
        int page,
        int pageSize,
        string? search,
        string? status,
        CancellationToken cancellationToken = default);

    Task<bool> UpdateClassStatusAsync(Guid classId, string status, CancellationToken cancellationToken = default);

    Task<AdminPagedResult<AdminSubscriptionOrderDto>> GetSubscriptionOrdersAsync(
        int page,
        int pageSize,
        string? status,
        string? search,
        CancellationToken cancellationToken = default);

    Task<AdminPagedResult<AdminAiRequestDto>> GetAiRequestsAsync(
        int page,
        int pageSize,
        string? search,
        CancellationToken cancellationToken = default);
}

