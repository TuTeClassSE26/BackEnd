namespace TuteClass.Application.Services.Schedules.Models;

/// <summary>
/// Input DTO for schedule creation (single date or recurring pattern).
/// </summary>
public sealed record CreateScheduleInput(
    Guid ClassId,
    List<DayScheduleInput> DailySchedules,
    bool IsRecurring,
    DateTime StartDate,
    string? RepeatType = null,
    int? Occurrences = null,
    DateTime? EndDate = null,
    string? Location = null,
    string? MeetingLink = null
);

public sealed record DayScheduleInput(
    DayOfWeek DayOfWeek,
    List<TimeSlotInput> TimeSlots
);

public sealed record TimeSlotInput(
    string StartTime,
    string EndTime
);

public sealed record CreateScheduleResultDto(
    int GeneratedSessionsCount,
    Guid? PatternId,
    string Message
);
