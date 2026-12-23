namespace TuteClass.Application.Services.Schedules.Models;

public sealed record UpdatePatternInput(
    IReadOnlyList<DayOfWeek> DaysOfWeek,
    string StartTime,
    string EndTime,
    string RepeatType,
    int? Occurrences,
    DateTime? EndDate,
    string? Location,
    string? MeetingLink,
    DateTime? EffectiveFrom,
    DateTime? StartDate);
