namespace TuteClass.Application.IRepository;

/// <summary>
/// Persistence port for Schedules. Add query/command methods here — do not create a duplicate repository interface.
/// </summary>
public interface IScheduleRepository
{
    Task<ClassSession?> GetSessionWithDetailsAsync(
        Guid sessionId,
        bool asNoTracking,
        CancellationToken cancellationToken = default);

    Task<bool> HasTeacherOverlapAsync(
        Guid teacherId,
        Guid excludedSessionId,
        DateTime startDateTime,
        DateTime endDateTime,
        CancellationToken cancellationToken = default);
}
