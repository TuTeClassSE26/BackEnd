using TuteClass.Application.Services.Schedules.Models;

namespace TuteClass.Application.Services.Schedules;

/// <summary>
/// Schedules use cases. Add methods here — do not create another service for this module.
/// </summary>
public interface IScheduleService
{
    Task<CalendarConfigDto> GetCalendarConfigAsync(
        Guid classId,
        CancellationToken cancellationToken = default);

    Task<SessionDetailDto> GetSessionAsync(
        Guid sessionId,
        CancellationToken cancellationToken = default);

    Task<SessionDetailDto> UpdateSessionAsync(
        Guid sessionId,
        UpdateSessionInput input,
        CancellationToken cancellationToken = default);
}
