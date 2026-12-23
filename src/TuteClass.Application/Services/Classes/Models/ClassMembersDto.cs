namespace TuteClass.Application.Services.Classes.Models;

public sealed record ClassMembersDto(
    Guid ClassId,
    string ClassName,
    ClassMemberTeacherDto Teacher,
    IReadOnlyList<ClassMemberStudentDto> Students,
    int TotalStudents);

public sealed record ClassMemberTeacherDto(
    Guid TeacherId,
    Guid UserId,
    string FullName,
    string? AvatarUrl);

public sealed record ClassMemberStudentDto(
    Guid StudentId,
    Guid UserId,
    string FullName,
    string? AvatarUrl,
    DateTime JoinedAt);
