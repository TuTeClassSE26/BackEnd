namespace TuteClass.Application.Services.Classes.Models;

/// <summary>
/// Teacher-owned class card for drawer "Lớp của tôi" (GET /api/classes/mine).
/// </summary>
public sealed record TeacherClassMineDto(
    Guid ClassId,
    string ClassName,
    int StudentCount,
    int PendingApprovalCount,
    string? ImageUrl,
    string Status,
    Guid? SubjectId = null,
    string? GradeLevel = null);
