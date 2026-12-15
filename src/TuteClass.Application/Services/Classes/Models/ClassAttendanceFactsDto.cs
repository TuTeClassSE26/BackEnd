namespace TuteClass.Application.Services.Classes.Models;

public sealed record CompletedAttendanceSessionDto(Guid SessionId, DateTime StartDateTime, DateTime EndDateTime);
public sealed record PresentAttendancePairDto(Guid StudentId, Guid SessionId);
public sealed record ClassAttendanceFactsDto(
    IReadOnlyList<CompletedAttendanceSessionDto> Sessions,
    IReadOnlyList<PresentAttendancePairDto> PresentPairs,
    IReadOnlyList<PresentAttendancePairDto>? RecordedPairs = null);

public sealed record StudentSessionAttendanceDto(
    Guid SessionId,
    DateTime StartDateTime,
    DateTime EndDateTime,
    string? AttendanceStatus,
    string SessionStatus = "Scheduled",
    string? LessonTitle = null);
