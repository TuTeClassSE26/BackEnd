namespace TuteClass.Application.Services.Schedules.Models;

public sealed record CalendarConfigDto(
    Guid ClassId,
    int SessionDurationMinutes,
    TeachingWindowDto TeachingWindow);

public sealed record TeachingWindowDto(string Start, string End);
