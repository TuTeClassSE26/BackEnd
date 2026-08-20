using TuteClass.Application.Common.Exceptions;

namespace TuteClass.Application.Services.Schedules.Validators;

/// <summary>
/// Shared Edit Session time-range checks.
/// </summary>
public static class ScheduleTimeRangeConstraints
{
    public const string InvalidTimeRangeCode = "Schedule.Session.InvalidTimeRange";

    public static void EnsureValidTimeRange(DateTime startUtc, DateTime endUtc)
    {
        if (endUtc <= startUtc)
        {
            throw new BadRequestException(
                "Session end must be after start.",
                InvalidTimeRangeCode);
        }
    }
}
