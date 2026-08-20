namespace TuteClass.Application.Services.Schedules;

/// <summary>
/// Parses SchedulePattern.DaysOfWeek stored as comma-separated names.
/// Accepts both Create values (Monday) and seed abbreviations (Mon).
/// </summary>
public static class DaysOfWeekParser
{
    public static IReadOnlyList<DayOfWeek> Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return [];
        }

        var days = new List<DayOfWeek>();
        foreach (var token in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (TryParseDay(token, out var day) && !days.Contains(day))
            {
                days.Add(day);
            }
        }

        return days;
    }

    public static string Format(IReadOnlyList<DayOfWeek> days)
        => string.Join(",", days.Distinct());

    public static bool AreEquivalent(string? stored, IReadOnlyList<DayOfWeek> incoming)
    {
        var left = Parse(stored).ToHashSet();
        var right = incoming.Distinct().ToHashSet();
        return left.SetEquals(right);
    }

    public static bool TryParseDay(string token, out DayOfWeek day)
    {
        day = default;
        if (Enum.TryParse(token, ignoreCase: true, out day) && Enum.IsDefined(day))
        {
            return true;
        }

        day = token.ToLowerInvariant() switch
        {
            "mon" or "monday" => DayOfWeek.Monday,
            "tue" or "tues" or "tuesday" => DayOfWeek.Tuesday,
            "wed" or "wednesday" => DayOfWeek.Wednesday,
            "thu" or "thur" or "thurs" or "thursday" => DayOfWeek.Thursday,
            "fri" or "friday" => DayOfWeek.Friday,
            "sat" or "saturday" => DayOfWeek.Saturday,
            "sun" or "sunday" => DayOfWeek.Sunday,
            _ => (DayOfWeek)(-1)
        };

        return Enum.IsDefined(day);
    }
}
