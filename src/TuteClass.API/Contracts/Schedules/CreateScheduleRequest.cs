using TuteClass.Application.Services.Schedules.Models;

namespace TuteClass.API.Contracts.Schedules;

public sealed record CreateScheduleRequest(
    Guid ClassId,
    List<DayScheduleInput> DailySchedules,
    bool IsRecurring,
    DateTime StartDate,
    string? RepeatType = null,
    int? Occurrences = null,
    DateTime? EndDate = null,
    string? Location = null,
    string? MeetingLink = null
)
{
    public CreateScheduleInput ToInput() => new(
        ClassId,
        DailySchedules,
        IsRecurring,
        StartDate,
        RepeatType,
        Occurrences,
        EndDate,
        Location,
        MeetingLink
    );
}
