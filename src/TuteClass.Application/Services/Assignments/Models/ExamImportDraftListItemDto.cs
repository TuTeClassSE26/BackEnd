namespace TuteClass.Application.Services.Assignments.Models;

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
    string? Title);

public sealed record ExamImportSaveDraftResultDto(
    Guid JobId,
    Guid AssignmentId,
    string Status,
    DateTime SavedAt,
    IReadOnlyList<ExamImportSaveDraftQuestionItemDto> Questions);

public sealed record ExamImportSaveDraftQuestionItemDto(
    Guid SourceQuestionId,
    Guid QuestionId,
    int OrderIndex,
    int ContentVersion = 1);
