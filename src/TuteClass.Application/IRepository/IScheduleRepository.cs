using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Schedules;

namespace TuteClass.Application.IRepository;

/// <summary>
/// Persistence port for Schedules. Add query/command methods here — do not create a duplicate repository interface.
/// </summary>
public interface IScheduleRepository
{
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

    Task<List<ClassSession>> GetSessionsForCalendarAsync(
        List<Guid> classIds,
        DateTime startDate,
        DateTime endDate,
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

    void AddSessions(IEnumerable<ClassSession> sessions);
}
