using TuteClass.Application.Services.Schedules.Models;

namespace TuteClass.API.Contracts.Schedules;

public sealed record ConvertToRecurringRequest(
    List<DayOfWeek> DaysOfWeek,
    string StartTime,
    string EndTime,
    DateTime StartDate,
    string RepeatType,
    int? Occurrences = null,
    DateTime? EndDate = null,
    string? Location = null,
    string? MeetingLink = null)
{
    public ConvertToRecurringInput ToInput() => new(
        DaysOfWeek,
        StartTime,
        EndTime,
        StartDate,
        RepeatType,
        Occurrences,
        EndDate,
        Location,
        MeetingLink);
}
