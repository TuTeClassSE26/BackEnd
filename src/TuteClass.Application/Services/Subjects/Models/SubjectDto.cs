namespace TuteClass.Application.Services.Subjects.Models;

public sealed record SubjectDto(
    Guid SubjectId,
    string SubjectName,
    string NormalizedName,
    string? Description,
    string Status,
    int ClassCount,
    int TeacherCount,
    DateTime CreatedAt
);

