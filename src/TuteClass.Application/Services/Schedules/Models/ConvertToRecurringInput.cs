namespace TuteClass.Application.Services.Schedules.Models;

public sealed record ConvertToRecurringInput(
    IReadOnlyList<DayOfWeek> DaysOfWeek,
    string StartTime,
    string EndTime,
    DateTime StartDate,
    string RepeatType,
    int? Occurrences,
    DateTime? EndDate,
    string? Location,
    string? MeetingLink);
