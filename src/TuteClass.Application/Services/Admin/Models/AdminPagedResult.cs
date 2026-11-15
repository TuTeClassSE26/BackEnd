using TuteClass.Application.Common.Exceptions;

namespace TuteClass.Application.Services.Admin.Models;

public sealed record AdminPagedResult<T>(
    IReadOnlyList<T> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages
)
{
    public static AdminPagedResult<T> Create(IReadOnlyList<T> items, int totalCount, int page, int pageSize)
    {
        var totalPages = pageSize > 0 ? (int)Math.Ceiling((double)totalCount / pageSize) : 0;
        return new AdminPagedResult<T>(items, totalCount, page, pageSize, totalPages);
    }
}

public static class AdminPaging
{
    public const int MaxPageSize = 100;

    public static void EnsureValid(int page, int pageSize)
    {
        if (page < 1 || pageSize < 1 || pageSize > MaxPageSize || (long)(page - 1) * pageSize > int.MaxValue)
            throw new BadRequestException("Phân trang không hợp lệ.");
    }
}
