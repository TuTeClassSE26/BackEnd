using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Time;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Schedules;

/// <summary>
/// Shared Create/Edit Session checks for Class Session Duration and Teacher Time Window.
/// M3-T01/T02 call this after loading class settings and the class teacher's window.
/// </summary>
public static class TeachingScheduleConstraints
{
    public const string InvalidTimeRangeCode = "Schedule.Session.InvalidTimeRange";
    public const string DurationMismatchCode = "Schedule.Session.DurationMismatch";
    public const string OutsideTeachingWindowCode = "Schedule.Session.OutsideTeachingWindow";

    public static void EnsureSessionTiming(
        DateTime startUtc,
        DateTime endUtc,
        int sessionDurationMinutes,
        TimeOnly teachingWindowStart,
        TimeOnly teachingWindowEnd)
    {
        if (sessionDurationMinutes < TeachingScheduleDefaults.MinSessionDurationMinutes ||
            sessionDurationMinutes > TeachingScheduleDefaults.MaxSessionDurationMinutes)
        {
            throw new BadRequestException(
                $"Session duration must be between {TeachingScheduleDefaults.MinSessionDurationMinutes} and {TeachingScheduleDefaults.MaxSessionDurationMinutes} minutes.",
                DurationMismatchCode);
        }

        if (endUtc <= startUtc)
        {
            throw new BadRequestException(
                "Session end must be after start.",
                InvalidTimeRangeCode);
        }

        var actualMinutes = (int)Math.Round((endUtc - startUtc).TotalMinutes, MidpointRounding.AwayFromZero);
        if (actualMinutes != sessionDurationMinutes)
        {
            throw new BadRequestException(
                $"Session duration must be {sessionDurationMinutes} minutes.",
                DurationMismatchCode);
        }

        var startLocal = VietnamDateTime.ToLocalTimeOfDay(startUtc);
        var endLocal = VietnamDateTime.ToLocalTimeOfDay(endUtc);

        if (startLocal < teachingWindowStart || endLocal > teachingWindowEnd)
        {
            throw new BadRequestException(
                $"Session must fit within the teacher's teaching window {TeachingTimeParser.ToApiString(teachingWindowStart)}–{TeachingTimeParser.ToApiString(teachingWindowEnd)} (Vietnam time).",
                OutsideTeachingWindowCode);
        }
    }
}
