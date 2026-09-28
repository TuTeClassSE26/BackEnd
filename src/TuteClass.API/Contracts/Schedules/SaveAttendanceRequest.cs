namespace TuteClass.API.Contracts.Schedules;

public sealed record SaveAttendanceStudentRequest(Guid StudentId, string? Status);

public sealed record SaveAttendanceRequest(
    int ExpectedVersion,
    string RosterToken,
    IReadOnlyList<SaveAttendanceStudentRequest> Students);
