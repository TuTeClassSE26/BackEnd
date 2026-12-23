namespace TuteClass.Application.Services.Schedules.Models;

public sealed record AttendanceStudentDto(Guid StudentId, string FullName, string? StudentCode, string? Status, DateTime? CheckedAt);
public sealed record AttendanceSheetDto(Guid SessionId, int Version, string RosterToken, DateTime ServerNow,
    DateTime StartDateTime, DateTime EndDateTime, DateTime? EditableUntil, bool HasOpened, bool CanEdit,
    string? LockReason, DateTime? SavedAt, IReadOnlyList<AttendanceStudentDto> Students);
public sealed record SaveAttendanceStudent(Guid StudentId, string? Status);
public sealed record SaveAttendanceInput(int ExpectedVersion, string RosterToken, IReadOnlyList<SaveAttendanceStudent> Students);
public sealed record StudentAbsenceDto(Guid ClassStudentId, Guid StudentId, Guid UserId, string FullName, int AbsentCount);
public sealed record AbsenceStatsDto(int TotalSessions, IReadOnlyList<StudentAbsenceDto> Students);
public sealed record MyAttendanceDto(Guid SessionId, string? Status, DateTime? CheckedAt, bool HasOpened,
    DateTime ServerNow, DateTime StartDateTime, DateTime EndDateTime, DateTime? EditableUntil,
    bool IsFinal, bool IsInRoster, string? LockReason);
