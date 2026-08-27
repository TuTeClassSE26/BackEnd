namespace TuteClass.Application.Services.Assignments.Models;

public sealed record TeacherAssignmentListItemDto(
    Guid AssignmentId,
    Guid ClassId,
    Guid? SessionId,
    Guid? LessonId,
    string Title,
    string? AssignmentType,
    bool IsExam,
    string? Description,
    DateTime? Deadline,
    int? DurationMinutes,
    bool AllowLateSubmission,
    string Status,
    int SubmittedCount,
    int TotalStudentCount,
    int NeedsGradingCount,
    TeacherAssignmentSessionDto? Session,
    Guid? ImportJobId);
