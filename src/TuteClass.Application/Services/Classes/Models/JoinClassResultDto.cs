namespace TuteClass.Application.Services.Classes.Models;

public sealed record JoinClassResultDto(
    Guid ClassId,
    Guid ClassStudentId,
    Guid StudentId,
    string ClassName,
    string EnrollmentStatus,
    DateTime JoinedAt);

