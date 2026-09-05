namespace TuteClass.API.Contracts.ExamImports;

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
    string Title);
