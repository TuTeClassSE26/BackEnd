using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments.Helpers;

/// <summary>
/// Shared authorization helper for teacher identity resolution and ownership checks.
/// Eliminates duplicated RequireTeacherAsync between ReviewService and PublishService.
/// </summary>
public static class TeacherAuthorizationHelper
{
    /// <summary>
    /// Resolves the authenticated teacher profile from the current user context.
    /// Throws UnauthorizedException if not authenticated,
    /// ForbiddenException if not a teacher or profile not found.
    /// </summary>
    public static async Task<TeacherProfile> RequireTeacherAsync(
        ICurrentUser currentUser,
        IUserRepository userRepository,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            throw new UnauthorizedException();
        }

        var userId = currentUser.UserId.Value;
        var teacher = await userRepository.GetTeacherProfileByUserIdAsync(userId, cancellationToken);
        if (teacher?.User?.Role is { } teacherRole && teacherRole.RoleName != RoleNames.Teacher)
        {
            logger.LogWarning(
                "User {UserId} has a teacher profile but role {RoleName}",
                userId,
                teacherRole.RoleName);
            throw new ForbiddenException("Định danh hiện tại không có quyền giáo viên.");
        }

        if (teacher is null)
        {
            var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: true, cancellationToken);
            if (user is null || user.Role?.RoleName != RoleNames.Teacher)
            {
                logger.LogWarning(
                    "Non-teacher user {UserId} attempted to access teacher-only resource",
                    userId);
                throw new ForbiddenException("Chỉ giáo viên mới có quyền thực hiện chức năng này.");
            }

            logger.LogWarning(
                "Teacher user {UserId} has no TeacherProfile record",
                userId);
            throw new ForbiddenException("Không tìm thấy hồ sơ giáo viên.");
        }

        return teacher;
    }
}
