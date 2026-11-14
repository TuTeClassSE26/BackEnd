namespace TuteClass.Application.Services.Subjects.Models;

public sealed record SubjectRequestDto(
    Guid SubjectRequestId,
    Guid RequestedByTeacherId,
    string TeacherName,
    string TeacherEmail,
    string SubjectName,
    string NormalizedName,
    string? Description,
    string Status,
    Guid? ReviewedByAdminId,
    string? AdminName,
    DateTime? ReviewedAt,
    string? ReviewNote,
    Guid? ApprovedSubjectId,
    DateTime CreatedAt
);

