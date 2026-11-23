namespace TuteClass.Application.Services.Assignments.Models;

public sealed record ExamImportReviewDto(
    Guid JobId,
    string Status,
    string ExamName,
    Guid SubjectId,
    string GradeId,
    Guid SessionId,
    string? PreviewUrl,
    string? PreviewReference,
    IReadOnlyList<ExamImportReviewQuestionDto> Questions,
    IReadOnlyList<ExamImportReviewIssueDto> ReviewIssues,
    int? DurationMinutes = null,
    IReadOnlyDictionary<string, string>? FigureUrls = null, Guid? ReviewVersion = null,
    Guid? TextbookSeriesId = null);

public sealed record ExamImportReviewQuestionDto(
    Guid QuestionId,
    int OrderIndex,
    string QuestionType,
    string Content,
    decimal Score,
    string? Explanation,
    IReadOnlyList<ExamImportReviewChoiceDto> Choices,
    IReadOnlyList<ExamImportReviewIssueDto> ReviewIssues,
    int? Sequence = null,
    string ContentFormat = "markdown",
    string? ImageKey = null,
    string? ImageUrl = null,
    IReadOnlyList<Guid>? SourceBlockIds = null,
    int? PageNumber = null,
    string? Rubric = null, int? QuestionVersion = null, string? QuestionSnapshotHash = null,
    QuestionVisualDto? Visual = null,
    Guid? CurriculumNodeId = null,
    Guid? ChapterNodeId = null,
    string? ChapterName = null,
    Guid? LessonNodeId = null,
    string? LessonName = null,
    string? KnowledgeName = null,
    string? CognitiveLevel = null,
    string? TagSource = null,
    decimal? TagConfidence = null,
    bool TagConfirmed = false,
    string? ContentRevision = null);

public sealed record ExamImportReviewChoiceDto(
    Guid OptionId,
    string Content,
    bool IsCorrect,
    int OrderIndex,
    string? Label = null);

public sealed record ExamImportReviewIssueDto(
    string Code,
    string Message,
    string Severity,
    string? Field = null);
