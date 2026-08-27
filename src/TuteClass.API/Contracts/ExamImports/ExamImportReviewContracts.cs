namespace TuteClass.API.Contracts.ExamImports;

public sealed record ExamImportReviewResponse(
    Guid JobId,
    string Status,
    string ExamName,
    Guid SubjectId,
    string GradeId,
    Guid SessionId,
    string? PreviewUrl,
    string? PreviewReference,
    IReadOnlyList<ExamImportReviewQuestionResponse> Questions,
    IReadOnlyList<ExamImportReviewIssueResponse> ReviewIssues);

public sealed record ExamImportReviewQuestionResponse(
    Guid QuestionId,
    int OrderIndex,
    string QuestionType,
    string Content,
    decimal Score,
    string? Explanation,
    IReadOnlyList<ExamImportReviewChoiceResponse> Choices,
    IReadOnlyList<ExamImportReviewIssueResponse> ReviewIssues);

public sealed record ExamImportReviewChoiceResponse(
    Guid OptionId,
    string Content,
    bool IsCorrect,
    int OrderIndex);

public sealed record ExamImportReviewIssueResponse(
    string Code,
    string Message,
    string Severity,
    string? Field = null);

public sealed record UpdateExamImportQuestionRequest(
    string Content,
    string? QuestionType,
    decimal? Score,
    int? OrderIndex,
    string? Explanation,
    IReadOnlyList<UpdateExamImportChoiceRequest> Choices);

public sealed record UpdateExamImportChoiceRequest(
    Guid? OptionId,
    string Content,
    bool IsCorrect,
    int OrderIndex);

public sealed record PublishedExamResponse(
    Guid JobId,
    Guid ExamId,
    string ExamName,
    Guid ClassId,
    Guid SessionId,
    int QuestionCount,
    decimal TotalScore,
    string Status,
    DateTime PublishedAt);
