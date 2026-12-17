using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Communication;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Application.Services.Schedules.Models;

namespace TuteClass.Application.IRepository;

/// <summary>
/// Persistence port for Schedules. Add query/command methods here — do not create a duplicate repository interface.
/// </summary>
public interface IScheduleRepository
{
    Task<ClassSession?> GetAttendanceSessionAsync(Guid sessionId, CancellationToken cancellationToken);
    Task<List<AttendanceStudentDto>> GetActiveAttendanceStudentsAsync(Guid classId, DateTime now, CancellationToken cancellationToken);
    Task<List<Guid>> GetCompletedSessionsWithoutAttendanceAsync(DateTime now, int limit, CancellationToken cancellationToken);
    Task<List<AttendanceStudentDto>> GetAttendanceStudentsAtSessionAsync(Guid classId, DateTime start, DateTime end, CancellationToken cancellationToken);
    Task<bool> IsAttendanceStudentEnrolledAsync(Guid classId, Guid studentId, CancellationToken cancellationToken);
    /// <summary>
    /// Absence counts of active students against every non-cancelled session of the class, including future ones.
    /// </summary>
    Task<AbsenceStatsDto> GetAbsenceStatsAsync(Guid classId, IReadOnlyCollection<Guid> studentIds, CancellationToken cancellationToken);
    void AddAttendance(TuteClass.Domain.Entities.Schedules.Attendance attendance);
    void AddAttendanceLesson(Lesson lesson);
    Task<T> WithAttendanceSessionLockAsync<T>(Guid sessionId, Func<Task<T>> action, CancellationToken cancellationToken);

    Task<bool> HasAttendanceAccessAsync(Guid sessionId, Guid studentId, CancellationToken ct);
    Task<ClassSession?> GetSessionWithDetailsAsync(
        Guid sessionId,
        bool asNoTracking,
        CancellationToken cancellationToken = default);

    Task<List<ClassSession>> GetActiveSessionsInClassRangeAsync(
        Guid classId,
        DateTime rangeStart,
        DateTime rangeEnd,
        CancellationToken cancellationToken = default);

    Task<bool> HasTeacherOverlapAsync(
        Guid teacherId,
        Guid excludedSessionId,
        DateTime startDateTime,
        DateTime endDateTime,
        CancellationToken cancellationToken = default);

    Task<List<ClassEntity>> GetUserAccessibleClassesAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    /// <summary>Non-deleted comments of a lesson with their author, oldest first.</summary>
    Task<List<Comment>> GetLessonCommentsAsync(
        Guid lessonId,
        CancellationToken cancellationToken = default);

    /// <summary>One non-deleted comment of a lesson, tracked for update, with its author.</summary>
    Task<Comment?> GetLessonCommentAsync(
        Guid lessonId,
        Guid commentId,
        CancellationToken cancellationToken = default);

    /// <summary>Non-deleted direct replies of a comment, tracked for update.</summary>
    Task<List<Comment>> GetCommentRepliesAsync(
        Guid parentCommentId,
        CancellationToken cancellationToken = default);

    void AddComment(Comment comment);

    /// <summary>All classes taught by the user, any class status, with their subject.</summary>
    Task<List<ClassEntity>> GetTeacherOwnedClassesAsync(
        Guid teacherUserId,
        CancellationToken cancellationToken = default);

    /// <summary>Non-deleted session counts per class, status, ended-before-now and starts-in-range.</summary>
    Task<List<SessionStatusCountRow>> GetSessionStatusCountsAsync(
        IReadOnlyCollection<Guid> classIds,
        DateTime nowUtc,
        DateTime rangeStart,
        DateTime rangeEnd,
        CancellationToken cancellationToken = default);

    Task<List<ClassSession>> GetSessionsForCalendarAsync(
        List<Guid> classIds,
        DateTime startDate,
        DateTime endDate,
        CancellationToken cancellationToken = default);

    Task<Dictionary<Guid, string>> GetAttendanceStatusesForStudentAsync(
        IReadOnlyList<Guid> sessionIds,
        Guid studentId,
        CancellationToken cancellationToken = default);

    Task<bool> HasConflictingSessionAsync(
        Guid classId,
        DateTime startDateTime,
        DateTime endDateTime,
        Guid? excludeSessionId = null,
        CancellationToken cancellationToken = default);

    Task AddSessionsAsync(
        IEnumerable<ClassSession> sessions,
        CancellationToken cancellationToken = default);

    Task AddPatternAsync(
        SchedulePattern pattern,
        CancellationToken cancellationToken = default);

    Task<SchedulePattern?> GetPatternWithClassAsync(
        Guid patternId,
        CancellationToken cancellationToken = default);

    Task<List<ClassSession>> GetSessionsByPatternIdAsync(
        Guid patternId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Nearest upcoming Scheduled session for the pattern (StartDateTime &gt;= utcNow),
    /// otherwise the most recent Scheduled session. Used for location/meetingLink on GET pattern.
    /// </summary>
    Task<ClassSession?> GetRepresentativeSessionForPatternAsync(
        Guid patternId,
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    Task<bool> HasTeacherOverlapAsync(
        Guid teacherId,
        IReadOnlyCollection<Guid> excludedSessionIds,
        DateTime startDateTime,
        DateTime endDateTime,
        CancellationToken cancellationToken = default);

    void AddPattern(SchedulePattern pattern);

    /// <summary>Ids of the given sessions that have a non-deleted assignment, linked by session or by its lesson.</summary>
    Task<List<Guid>> GetSessionIdsWithAssignmentsAsync(
        IReadOnlyCollection<Guid> sessionIds,
        CancellationToken cancellationToken = default);

    void AddSessions(IEnumerable<ClassSession> sessions);
}
