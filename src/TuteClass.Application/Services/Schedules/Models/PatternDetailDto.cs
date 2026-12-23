namespace TuteClass.Application.Services.Schedules.Models;

public sealed record PatternDetailDto(
    Guid PatternId,
    Guid ClassId,
    IReadOnlyList<DayOfWeek> DaysOfWeek,
    string StartTime,
    string EndTime,
    DateTime StartDate,
    DateTime? EndDate,
    string RepeatType,
    int? Occurrences,
    string? Location,
    string? MeetingLink);
