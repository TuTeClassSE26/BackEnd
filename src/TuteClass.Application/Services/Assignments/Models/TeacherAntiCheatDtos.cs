namespace TuteClass.Application.Services.Assignments.Models;

public sealed record AntiCheatPage<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize);
public sealed record ViolationTypeCountDto(string Type, int Count);
public sealed record TeacherAntiCheatAttemptDto(Guid AttemptId, Guid StudentId, string StudentName,
    int ViolationCount, string Status, DateTime StartedAt, DateTime? SubmittedAt, DateTime? LastViolationAt,
    IReadOnlyList<ViolationTypeCountDto> CountsByType);
public sealed record ViolationEventDto(Guid Id, string Type, DateTime OccurredAt, DateTime? ClientOccurredAt);
public sealed record TeacherViolationDto(Guid Id, int Number, string Type, DateTime OccurredAt,
    IReadOnlyList<ViolationEventDto> Events);
