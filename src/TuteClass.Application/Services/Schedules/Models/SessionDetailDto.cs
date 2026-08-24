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
    LessonSummaryDto? Lesson);

public sealed record LessonSummaryDto(
    Guid LessonId,
    string Title,
    string? ContentSummary,
    string? TeacherNote);
