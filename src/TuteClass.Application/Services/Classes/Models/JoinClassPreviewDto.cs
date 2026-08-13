namespace TuteClass.Application.Services.Classes.Models;

public sealed record JoinClassPreviewDto(
    Guid ClassId,
    string ClassName,
    string SubjectName,
    string GradeLevel,
    string TeacherDisplayName,
    string? ImageUrl,
    bool RequireStudentApproval,
    string Status);
