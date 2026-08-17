namespace TuteClass.Domain.Enums;

/// <summary>
/// Default Class Session Duration and Teacher Time Window used by calendar UI and session validation.
/// Window times are Vietnam civil time (UTC+7).
/// </summary>
public static class TeachingScheduleDefaults
{
    public const int DefaultSessionDurationMinutes = 90;
    public const int MinSessionDurationMinutes = 15;
    public const int MaxSessionDurationMinutes = 240;

    public static readonly TimeOnly DefaultTeachingWindowStart = new(7, 0);
    public static readonly TimeOnly DefaultTeachingWindowEnd = new(21, 0);
}
