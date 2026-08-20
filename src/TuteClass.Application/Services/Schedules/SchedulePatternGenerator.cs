using TuteClass.Application.Common.Time;
using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Schedules;

public sealed class SchedulePatternGenerator : ISchedulePatternGenerator
{
    public const int MaxWeeksCap = 26;
    public const int DefaultOccurrenceCap = 50;

    public IReadOnlyList<ScheduleOccurrence> Generate(GeneratePatternOccurrencesInput input)
    {
        if (input.DaysOfWeek.Count == 0)
        {
            return [];
        }

        if (!TeachingTimeParser.TryParse(input.StartTime, out var startTime) ||
            !TeachingTimeParser.TryParse(input.EndTime, out var endTime))
        {
            return [];
        }

        var startDate = input.StartDate.Date;
        var mode = NormalizeRepeatEndType(input.RepeatEndType);
        var maxEndDate = input.EndDate?.Date ?? startDate.AddMonths(6);
        var targetOccurrences = input.Occurrences ?? DefaultOccurrenceCap;
        var isUntilDate = mode == RepeatEndType.UntilDate;
        var isOccurrences = mode is RepeatEndType.AfterOccurrences;

        var occurrences = new List<ScheduleOccurrence>();
        var currentDate = startDate;
        var weekCount = 0;

        while (weekCount < MaxWeeksCap && currentDate <= maxEndDate)
        {
            var weekStartDate = currentDate;

            foreach (var dayOfWeek in input.DaysOfWeek.Distinct())
            {
                var dayOffset = ((int)dayOfWeek - (int)weekStartDate.DayOfWeek + 7) % 7;
                var sessionDate = weekStartDate.AddDays(dayOffset);

                if (sessionDate < startDate)
                {
                    continue;
                }

                if (isUntilDate && input.EndDate.HasValue && sessionDate > input.EndDate.Value.Date)
                {
                    continue;
                }

                if (isOccurrences && occurrences.Count >= targetOccurrences)
                {
                    break;
                }

                var startDateTime = DateTime.SpecifyKind(sessionDate.Add(startTime.ToTimeSpan()), DateTimeKind.Utc);
                var endDateTime = DateTime.SpecifyKind(sessionDate.Add(endTime.ToTimeSpan()), DateTimeKind.Utc);
                occurrences.Add(new ScheduleOccurrence(sessionDate, startDateTime, endDateTime));
            }

            if (isOccurrences && occurrences.Count >= targetOccurrences)
            {
                break;
            }

            currentDate = currentDate.AddDays(7);
            weekCount++;
        }

        return occurrences;
    }

    public static RepeatEndType NormalizeRepeatEndType(string? value)
    {
        if (string.Equals(value, "Occurrences", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(value, nameof(RepeatEndType.AfterOccurrences), StringComparison.OrdinalIgnoreCase))
        {
            return RepeatEndType.AfterOccurrences;
        }

        if (string.Equals(value, nameof(RepeatEndType.UntilDate), StringComparison.OrdinalIgnoreCase))
        {
            return RepeatEndType.UntilDate;
        }

        return RepeatEndType.None;
    }

    public static string ToStoredRepeatEndType(string? value)
    {
        var normalized = NormalizeRepeatEndType(value);
        return normalized == RepeatEndType.AfterOccurrences &&
               string.Equals(value, "Occurrences", StringComparison.OrdinalIgnoreCase)
            ? "Occurrences"
            : normalized.ToString();
    }
}
