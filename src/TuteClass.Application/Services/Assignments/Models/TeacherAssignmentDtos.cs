using TuteClass.Domain.Entities.Assignments;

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

public sealed record TeacherAssignmentSessionDto(
    Guid SessionId,
    DateTime StartDateTime,
    DateTime EndDateTime,
    string Status,
    TeacherAssignmentSessionLessonDto? Lesson);

public sealed record TeacherAssignmentSessionLessonDto(
    Guid LessonId,
    int? LessonNumber,
    string? Title);

public sealed record TeacherAssignmentListQueryResult(
    IReadOnlyList<Assignment> Assignments,
    int TotalStudentCount,
    IReadOnlyDictionary<Guid, TeacherAssignmentAttemptStats> AttemptStatsByAssignmentId,
    IReadOnlyDictionary<Guid, Guid> ImportJobIdByAssignmentId);

public sealed record TeacherAssignmentAttemptStats(
    int SubmittedCount,
    int NeedsGradingCount);
