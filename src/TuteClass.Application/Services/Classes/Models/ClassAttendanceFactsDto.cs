namespace TuteClass.Application.Services.Classes.Models;

public sealed record CompletedAttendanceSessionDto(Guid SessionId, DateTime StartDateTime, DateTime EndDateTime);
public sealed record PresentAttendancePairDto(Guid StudentId, Guid SessionId);
public sealed record ClassAttendanceFactsDto(
    IReadOnlyList<CompletedAttendanceSessionDto> Sessions,
    IReadOnlyList<PresentAttendancePairDto> PresentPairs);
