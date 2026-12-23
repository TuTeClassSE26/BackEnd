using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Subscriptions.Helpers;

internal static class SubscriptionAuthorization
{
    public static async Task<Guid> TeacherAsync(IUserRepository users, ICurrentUser current, CancellationToken ct)
    {
        if (!current.IsAuthenticated || current.UserId is null) throw new UnauthorizedException();
        var user = await users.GetByIdWithProfilesAsync(current.UserId.Value, true, ct);
        if (user?.Role.RoleName != RoleNames.Teacher || user.TeacherProfile is null)
            throw new ForbiddenException("Chỉ giáo viên được mua gói.");
        return user.TeacherProfile.TeacherId;
    }

    public static async Task AdminAsync(IUserRepository users, ICurrentUser current, CancellationToken ct)
    {
        if (!current.IsAuthenticated || current.UserId is null) throw new UnauthorizedException();
        var user = await users.GetByIdWithProfilesAsync(current.UserId.Value, true, ct);
        if (user?.Role.RoleName != RoleNames.Admin) throw new ForbiddenException("Chỉ quản trị viên được thực hiện thao tác này.");
    }
}
