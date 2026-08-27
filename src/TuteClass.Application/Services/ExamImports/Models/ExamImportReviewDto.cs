namespace TuteClass.Application.Services.ExamImports.Models;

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
    IReadOnlyList<ExamImportReviewIssueDto> ReviewIssues);

public sealed record ExamImportReviewQuestionDto(
    Guid QuestionId,
    int OrderIndex,
    string QuestionType,
    string Content,
    decimal Score,
    string? Explanation,
    IReadOnlyList<ExamImportReviewChoiceDto> Choices,
    IReadOnlyList<ExamImportReviewIssueDto> ReviewIssues);

public sealed record ExamImportReviewChoiceDto(
    Guid OptionId,
    string Content,
    bool IsCorrect,
    int OrderIndex);

public sealed record ExamImportReviewIssueDto(
    string Code,
    string Message,
    string Severity,
    string? Field = null);
