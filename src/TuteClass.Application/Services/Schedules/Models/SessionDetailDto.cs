namespace TuteClass.Application.Services.Schedules.Models;

public sealed record SessionDetailDto(
    Guid SessionId,
    Guid ClassId,
    string ClassName,
    string SubjectName,
    Guid? PatternId,
    DateTime StartDateTime,
    DateTime EndDateTime,
    string Status,
    string? Location,
    string? MeetingLink,
    string? CancellationReason,
    int SessionDurationMinutes,
    LessonSummaryDto? Lesson,
    IReadOnlyList<SessionAssignmentSummaryDto> Assignments);

public sealed record LessonSummaryDto(
    Guid LessonId,
    string Title,
    string? ContentSummary,
    string? TeacherNote);

public sealed record SessionAssignmentSummaryDto(
    Guid AssignmentId,
    string Title,
    bool IsExam,
    string? AssignmentType,
    DateTime? Deadline,
    int? DurationMinutes,
    decimal? TotalScore,
    string Status,
    int? SubmittedCount,
    int? TotalStudentCount);
