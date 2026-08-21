namespace TuteClass.Application.Common.Time;

/// <summary>
/// Converts between UTC instants and Vietnam civil time (UTC+7, no DST).
/// </summary>
public static class VietnamDateTime
{
    public static TimeZoneInfo TimeZone { get; } = Resolve();

    public static TimeOnly ToLocalTimeOfDay(DateTime utc)
    {
        var utcValue = utc.Kind switch
        {
            DateTimeKind.Utc => utc,
            DateTimeKind.Local => utc.ToUniversalTime(),
            _ => DateTime.SpecifyKind(utc, DateTimeKind.Utc)
        };

        var local = TimeZoneInfo.ConvertTimeFromUtc(utcValue, TimeZone);
        return TimeOnly.FromDateTime(local);
    }

    public static DateTime ToLocalDateTime(DateTime utc)
    {
        var utcValue = utc.Kind switch
        {
            DateTimeKind.Utc => utc,
            DateTimeKind.Local => utc.ToUniversalTime(),
            _ => DateTime.SpecifyKind(utc, DateTimeKind.Utc)
        };

        return TimeZoneInfo.ConvertTimeFromUtc(utcValue, TimeZone);
    }

    /// <summary>
    /// Interprets <paramref name="vietnamDate"/> + <paramref name="timeOfDay"/> as Vietnam civil time
    /// and returns the corresponding UTC instant (Kind=Utc).
    /// </summary>
    public static DateTime ToUtc(DateTime vietnamDate, TimeOnly timeOfDay)
    {
        var local = DateTime.SpecifyKind(
            vietnamDate.Date.Add(timeOfDay.ToTimeSpan()),
            DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(local, TimeZone);
    }

    private static TimeZoneInfo Resolve()
    {
        foreach (var id in new[] { "Asia/Ho_Chi_Minh", "SE Asia Standard Time" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (TimeZoneNotFoundException)
            {
            }
            catch (InvalidTimeZoneException)
            {
            }
        }

        return TimeZoneInfo.CreateCustomTimeZone(
            "ICT",
            TimeSpan.FromHours(7),
            "Indochina Time",
            "Indochina Time");
    }
}
