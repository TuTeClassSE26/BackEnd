namespace TuteClass.Application.Services.Schedules.Models;

/// <summary>
/// Response payload for calendar view API (GET /api/schedules/calendar).
/// </summary>
public sealed record ScheduleCalendarResponseDto(
    CalendarDateRangeDto DateRange,
    Guid? FocusedClassId,
    List<ClassItemDto> Classes,
    List<CalendarSessionDto> Sessions
);

public sealed record CalendarDateRangeDto(
    DateTime StartDate,
    DateTime EndDate
);

public sealed record ClassItemDto(
    Guid ClassId,
    string ClassName,
    string SubjectName,
    bool IsFocused,
    string? ClassStatus = null,
    string? GradeLevel = null
);

public sealed record CalendarSessionDto(
    Guid SessionId,
    Guid ClassId,
    Guid? PatternId,
    string ClassName,
    string SubjectName,
    DateTime StartDateTime,
    DateTime EndDateTime,
    string TimeDisplay,
    bool IsOnline,
    string LocationDisplay,
    string? Location,
    string? MeetingLink,
    string Status,
    bool IsFocused,
    bool IsMuted,
    string? MyAttendanceStatus
);
