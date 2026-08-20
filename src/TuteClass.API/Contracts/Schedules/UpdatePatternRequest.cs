using TuteClass.Application.Services.Schedules.Models;

namespace TuteClass.API.Contracts.Schedules;

public sealed record UpdatePatternRequest(
    List<DayOfWeek> DaysOfWeek,
    string StartTime,
    string EndTime,
    string RepeatType,
    int? Occurrences = null,
    DateTime? EndDate = null,
    string? Location = null,
    string? MeetingLink = null,
    DateTime? EffectiveFrom = null,
    DateTime? StartDate = null)
{
    public UpdatePatternInput ToInput() => new(
        DaysOfWeek,
        StartTime,
        EndTime,
        RepeatType,
        Occurrences,
        EndDate,
        Location,
        MeetingLink,
        EffectiveFrom,
        StartDate);
}
