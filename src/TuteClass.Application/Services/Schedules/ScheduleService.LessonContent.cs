using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Validation;
using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Application.Services.Schedules.Validators;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.Services.Schedules;

public sealed partial class ScheduleService
{
    /// <summary>
    /// Edits the lesson information of a session (title, content, private teacher note). Unlike schedule changes it
    /// stays allowed after attendance was taken, so a teacher can complete the lesson record after class.
    /// </summary>
    public async Task<LessonSummaryDto> UpdateSessionLessonAsync(
        Guid sessionId,
        UpdateSessionLessonInput input,
        CancellationToken cancellationToken = default)
    {
        EnsureSessionId(sessionId);
        await (updateSessionLessonInputValidator ?? new UpdateSessionLessonInputValidator())
            .ValidateAndThrowAppAsync(input, cancellationToken);

        var user = await GetCurrentUserAsync(cancellationToken);
        var session = await scheduleRepository.GetSessionWithDetailsAsync(
                sessionId,
                asNoTracking: false,
                cancellationToken)
            ?? throw new NotFoundException(nameof(ClassSession), sessionId);
        EnsureTeacherOwnsClass(user, session.Class);

        var lesson = EnsureSessionLesson(session);
        lesson.Title = input.Title?.Trim() ?? string.Empty;
        lesson.ContentSummary = NormalizeNullable(input.ContentSummary);
        lesson.TeacherNote = NormalizeNullable(input.TeacherNote);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Session lesson updated; RequestedByUserId={RequestedByUserId}, SessionId={SessionId}, LessonId={LessonId}",
            user.UserId,
            session.SessionId,
            lesson.LessonId);

        return new LessonSummaryDto(lesson.LessonId, lesson.Title, lesson.ContentSummary, lesson.TeacherNote);
    }

    private static bool IsClassTeacher(User user, ClassEntity classEntity)
        => user.TeacherProfile is not null && classEntity.TeacherId == user.TeacherProfile.TeacherId;

    private static void EnsureTeacherOwnsClass(User user, ClassEntity classEntity)
    {
        if (!IsClassTeacher(user, classEntity))
        {
            throw new ForbiddenException("Chỉ giáo viên của lớp mới được sửa thông tin buổi học.");
        }
    }

    /// <summary>Returns the session's lesson, creating an empty one when the session has none yet.</summary>
    private Lesson EnsureSessionLesson(ClassSession session)
    {
        if (session.Lesson is not null)
        {
            return session.Lesson;
        }

        var lesson = new Lesson { SessionId = session.SessionId, Session = session, Title = string.Empty };
        session.Lesson = lesson;
        scheduleRepository.AddAttendanceLesson(lesson);
        return lesson;
    }
}
