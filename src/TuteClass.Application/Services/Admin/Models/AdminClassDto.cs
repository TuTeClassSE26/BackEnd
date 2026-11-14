namespace TuteClass.Application.Services.Admin.Models;

public sealed record AdminClassDto(
    Guid ClassId,
    string ClassName,
    string GradeLevel,
    Guid TeacherId,
    string TeacherName,
    string TeacherEmail,
    Guid? SubjectId,
    string? SubjectName,
    decimal FeeAmount,
    string FeeType,
    string Status,
    int StudentCount,
    DateTime CreatedAt
);
