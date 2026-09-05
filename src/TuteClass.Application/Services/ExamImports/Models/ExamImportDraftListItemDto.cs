namespace TuteClass.Application.Services.ExamImports.Models;

public sealed record ExamImportDraftListItemDto(
    Guid JobId,
    Guid ClassId,
    Guid SessionId,
    string ExamName,
    string Status,
    DateTime CreatedAt,
    ExamImportDraftSessionDto? Session);

public sealed record ExamImportDraftSessionDto(
    Guid SessionId,
    DateTime StartDateTime,
    DateTime EndDateTime,
    string Status,
    ExamImportDraftSessionLessonDto? Lesson);

public sealed record ExamImportDraftSessionLessonDto(
    Guid LessonId,
    int? LessonNumber,
    string Title);
