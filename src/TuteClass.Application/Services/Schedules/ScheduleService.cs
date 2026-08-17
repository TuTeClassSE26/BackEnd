using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.Time;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Schedules;

/// <summary>
/// Schedules use cases. Inject repositories/ports and implement additional methods in this class.
/// </summary>
public sealed class ScheduleService(
    IClassRepository classRepository,
    IUserRepository userRepository,
    ICurrentUser currentUser,
    ILogger<ScheduleService> logger) : IScheduleService
{
    public async Task<CalendarConfigDto> GetCalendarConfigAsync(
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        if (classId == Guid.Empty)
        {
            logger.LogWarning(
                "Calendar config rejected; ClassId is empty. RequestedByUserId={RequestedByUserId}, Outcome={Outcome}",
                currentUser.UserId,
                "Schedule.CalendarConfig.ClassIdRequired");
            throw new BadRequestException("ClassId is required.", "Schedule.CalendarConfig.ClassIdRequired");
        }

        var classEntity = await EnsureClassParticipantAsync(classId, cancellationToken);

        var duration = classEntity.ClassSettings?.SessionDurationMinutes
            ?? TeachingScheduleDefaults.DefaultSessionDurationMinutes;

        var teacher = classEntity.Teacher
            ?? throw new NotFoundException(nameof(TeacherProfile), classEntity.TeacherId);

        var config = new CalendarConfigDto(
            classEntity.ClassId,
            duration,
            new TeachingWindowDto(
                TeachingTimeParser.ToApiString(teacher.TeachingWindowStart),
                TeachingTimeParser.ToApiString(teacher.TeachingWindowEnd)));

        logger.LogInformation(
            "Calendar config loaded; RequestedByUserId={RequestedByUserId}, ClassId={ClassId}, " +
            "SessionDurationMinutes={SessionDurationMinutes}, TeachingWindowStart={TeachingWindowStart}, " +
            "TeachingWindowEnd={TeachingWindowEnd}",
            currentUser.UserId,
            config.ClassId,
            config.SessionDurationMinutes,
            config.TeachingWindow.Start,
            config.TeachingWindow.End);

        return config;
    }

    /// <summary>
    /// Teacher who owns the class, or an Active enrolled student.
    /// </summary>
    private async Task<ClassEntity> EnsureClassParticipantAsync(
        Guid classId,
        CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            throw new UnauthorizedException();
        }

        var userId = currentUser.UserId.Value;
        var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: true, cancellationToken)
            ?? throw new NotFoundException(nameof(User), userId);

        var classEntity = await classRepository.GetByIdWithDetailsAsync(classId, cancellationToken)
            ?? throw new NotFoundException(nameof(ClassEntity), classId);

        if (user.TeacherProfile is not null &&
            classEntity.TeacherId == user.TeacherProfile.TeacherId)
        {
            return classEntity;
        }

        if (user.StudentProfile is not null)
        {
            var enrolled = await classRepository.ActiveEnrollmentExistsAsync(
                classId,
                user.StudentProfile.StudentId,
                cancellationToken);
            if (enrolled)
            {
                return classEntity;
            }
        }

        logger.LogWarning(
            "Calendar config denied; user is not a participant. RequestedByUserId={RequestedByUserId}, ClassId={ClassId}",
            userId,
            classId);
        throw new ForbiddenException("You do not have access to this class.");
    }
}
