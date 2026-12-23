namespace TuteClass.API.Contracts.Assignments;

public sealed record ExamImportDraftListItemResponse(
    Guid JobId,
    Guid ClassId,
    Guid SessionId,
    string ExamName,
    string Status,
    DateTime CreatedAt,
    ExamImportDraftSessionResponse? Session);

public sealed record ExamImportDraftSessionResponse(
    Guid SessionId,
    DateTime StartDateTime,
    DateTime EndDateTime,
    string Status,
    ExamImportDraftSessionLessonResponse? Lesson);

public sealed record ExamImportDraftSessionLessonResponse(
    Guid LessonId,
    int? LessonNumber,
    string? Title);

public sealed record ExamImportSaveDraftResponse(
    Guid JobId,
    Guid AssignmentId,
    string Status,
    DateTime SavedAt,
    IReadOnlyList<ExamImportSaveDraftQuestionResponse> Questions);

public sealed record ExamImportSaveDraftQuestionResponse(
    Guid SourceQuestionId,
    Guid QuestionId,
    int OrderIndex,
    int ContentVersion = 1);
