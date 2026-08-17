using System.Globalization;

namespace TuteClass.Application.Common.Time;

/// <summary>
/// Parses and formats teaching-window clock times as <c>HH:mm</c> (Vietnam civil time).
/// </summary>
public static class TeachingTimeParser
{
    public const string ApiFormat = "HH:mm";

    private static readonly string[] AcceptedFormats = [ApiFormat, "HH:mm:ss"];

    public static bool TryParse(string? value, out TimeOnly time)
    {
        time = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        return TimeOnly.TryParseExact(
            value.Trim(),
            AcceptedFormats,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out time);
    }

    public static string ToApiString(TimeOnly time)
        => time.ToString(ApiFormat, CultureInfo.InvariantCulture);
}
