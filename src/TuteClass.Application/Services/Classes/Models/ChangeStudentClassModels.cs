namespace TuteClass.Application.Services.Classes.Models;

public sealed record ChangeStudentClassInput(Guid TargetClassId);

public sealed record ChangeStudentClassResultDto(
    Guid StudentId,
    Guid SourceClassId,
    string SourceClassName,
    string SourceStatus,
    Guid TargetClassId,
    string TargetClassName,
    string TargetStatus,
    DateTime JoinedAt);
