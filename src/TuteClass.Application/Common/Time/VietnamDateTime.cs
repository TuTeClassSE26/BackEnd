namespace TuteClass.Application.Common.Time;

/// <summary>
/// Converts stored UTC instants to Vietnam civil time (UTC+7, no DST).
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
