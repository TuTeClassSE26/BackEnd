namespace TuteClass.Application.Services.Classes.Models;

public sealed record LeaveClassResultDto(
    Guid ClassId,
    Guid StudentId,
    Guid ClassStudentId,
    string EnrollmentStatus,
    DateTime LeftAt);
