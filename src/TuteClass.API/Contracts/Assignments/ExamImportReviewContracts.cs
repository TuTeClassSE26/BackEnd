using TuteClass.Application.Services.Assignments.Models;
namespace TuteClass.API.Contracts.Assignments;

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
    IReadOnlyList<ExamImportReviewIssueResponse> ReviewIssues,
    int? DurationMinutes = null,
    IReadOnlyDictionary<string, string>? FigureUrls = null, Guid? ReviewVersion = null,
    Guid? TextbookSeriesId = null);

public sealed record ExamImportReviewQuestionResponse(
    Guid QuestionId,
    int OrderIndex,
    string QuestionType,
    string Content,
    decimal Score,
    string? Explanation,
    IReadOnlyList<ExamImportReviewChoiceResponse> Choices,
    IReadOnlyList<ExamImportReviewIssueResponse> ReviewIssues,
    int? Sequence = null,
    string ContentFormat = "markdown",
    string? ImageKey = null,
    string? ImageUrl = null,
    IReadOnlyList<Guid>? SourceBlockIds = null,
    int? PageNumber = null,
    string? Rubric = null, int? QuestionVersion = null, string? QuestionSnapshotHash = null,
    TuteClass.Application.Services.Assignments.Models.QuestionVisualDto? Visual = null,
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

public sealed record ExamImportReviewChoiceResponse(
    Guid OptionId,
    string Content,
    bool IsCorrect,
    int OrderIndex,
    string? Label = null);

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
    IReadOnlyList<UpdateExamImportChoiceRequest> Choices,
    string? Rubric = null,
    int? ExpectedQuestionVersion = null,
    string? ExpectedSnapshotHash = null,
    bool UpdateTags = false,
    Guid? CurriculumNodeId = null,
    string? CognitiveLevel = null,
    bool TagConfirmed = false,
    string? ExpectedContentRevision = null,
    bool DropFigure = false,
    string? FigureSource = null);

public sealed record UpdateExamImportChoiceRequest(
    Guid? OptionId,
    string Content,
    bool IsCorrect,
    int OrderIndex,
    string? Label = null);

public sealed record PublishedExamResponse(
    Guid JobId,
    Guid ExamId,
    string ExamName,
    Guid ClassId,
    Guid SessionId,
    DateTime Deadline,
    int? DurationMinutes,
    int QuestionCount,
    decimal TotalScore,
    string Status,
    DateTime PublishedAt);

public sealed record PublishExamRequest(
    Guid SessionId,
    DateTime Deadline,
    int? DurationMinutes,
    string? ExamName = null, Guid? ExpectedReviewVersion = null,
    IReadOnlyList<VisualPublishBindingRequest>? ExpectedQuestions = null);

public sealed record UpdateExamImportQuestionScoresRequest(
    IReadOnlyList<UpdateExamImportQuestionScoreItemRequest> Questions);

public sealed record UpdateExamImportQuestionScoreItemRequest(
    Guid QuestionId,
    decimal Score);

public sealed record ExamImportQuestionScoresResponse(
    Guid JobId,
    decimal TotalScore,
    IReadOnlyList<ExamImportQuestionScoreItemResponse> Questions);

public sealed record ExamImportQuestionScoreItemResponse(
    Guid QuestionId,
    decimal Score);

public sealed record RequestExamImportQuestionAiEditRequest(
    string Prompt,
    string Content,
    string? QuestionType,
    string? Explanation,
    IReadOnlyList<UpdateExamImportChoiceRequest>? Choices,
    ExamImportQuestionAiEditFigureRequest? Figure = null,
    string? ChapterName = null,
    string? LessonName = null,
    string? CognitiveLevel = null,
    string? KnowledgeName = null);

public sealed record ExamImportQuestionAiEditFigureRequest(string? FigureSource, bool HasFigure);

public sealed record ExamImportQuestionAiEditAcceptedResponse(Guid EditId, string Status);

public sealed record ExamImportQuestionAiEditResponse(
    Guid EditId,
    Guid JobId,
    Guid QuestionId,
    string Status,
    string? Warning,
    string? ErrorMessage,
    ExamImportReviewQuestionResponse? ProposedQuestion,
    // After applying the proposal the client draws a figure for the question, from FigureSource when present.
    bool NeedsVisual = false,
    string? FigureSource = null,
    // none | keep | redraw | remove: what the client does with the figure when the proposal is applied.
    string FigureAction = "none",
    string? FigurePreviewUrl = null);
