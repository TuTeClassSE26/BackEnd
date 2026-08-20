namespace TuteClass.Application.Services.Schedules.Models;

public sealed record GeneratePatternOccurrencesInput(
    IReadOnlyList<DayOfWeek> DaysOfWeek,
    string StartTime,
    string EndTime,
    DateTime StartDate,
    string? RepeatEndType,
    int? Occurrences,
    DateTime? EndDate);
