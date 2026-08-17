namespace TuteClass.Application.Services.Classes.Models;

public sealed record RemoveStudentFromClassInput(Guid ClassId, Guid StudentId);

public sealed record RemoveStudentFromClassResultDto(
    Guid ClassId,
    Guid StudentId,
    Guid ClassStudentId,
    string EnrollmentStatus,
    DateTime RemovedAt);
