using System.Text.Json.Serialization;

namespace TuteClass.Application.Services.Assignments.Models;

public sealed record StudentExamSummaryDto(
    Guid ExamId,
    string Name,
    string? Description,
    string ClassName,
    string SubjectName,
    int QuestionCount,
    int? DurationMinutes,
    decimal? TotalScore,
    DateTime AvailableFrom,
    DateTime? AvailableUntil,
    string AttemptStatus,
    Guid? LatestAttemptId,
    Guid ClassId = default,
    bool AllStudentsCompleted = false,
    bool CanViewScore = false,
    decimal? Score = null);

public sealed record StudentExamDetailDto(
    Guid ExamId,
    string Name,
    string? Description,
    string ClassName,
    string SubjectName,
    int? DurationMinutes,
    int QuestionCount,
    decimal? TotalScore,
    DateTime AvailableFrom,
    DateTime? AvailableUntil,
    string AttemptStatus,
    Guid? CurrentAttemptId,
    Guid ClassId = default);

public sealed record StudentAttemptStartDto(
    Guid AttemptId,
    Guid ExamId,
    string ExamName,
    DateTime StartedAt,
    DateTime ExpiresAt,
    int? DurationMinutes,
    string Status,
    int ViolationCount = 0,
    string SessionStatus = "ACTIVE",
    string? SubmitReason = null);

public sealed record StudentAttemptDto(
    Guid AttemptId,
    Guid ExamId,
    string ExamTitle,
    DateTime StartedAt,
    DateTime ExpiresAt,
    int? DurationMinutes,
    string Status,
    IReadOnlyList<StudentQuestionDto> Questions,
    IReadOnlyList<StudentSavedAnswerDto> SavedAnswers,
    int ViolationCount = 0,
    string SessionStatus = "ACTIVE",
    string? SubmitReason = null,
    [property: JsonPropertyName("figureUrls")] IReadOnlyDictionary<string, string>? FigureUrls = null,
    [property: JsonPropertyName("figurePreviewUrls")] IReadOnlyDictionary<string, string>? FigurePreviewUrls = null);

public sealed record StudentQuestionDto(
    Guid QuestionId,
    int OrderIndex,
    string QuestionType,
    string Content,
    decimal Score,
    IReadOnlyList<StudentChoiceDto> Choices,
    PublishedVisualDto? Visual = null, int? QuestionVersion = null, string? QuestionSnapshotHash = null);

public sealed record StudentChoiceDto(
    Guid OptionId,
    string Content,
    int? OrderIndex);

public sealed record StudentSavedAnswerDto(
    Guid QuestionId,
    Guid? SelectedOptionId,
    string? AnswerText,
    decimal? Score = null,
    string? Feedback = null,
    decimal? AiSuggestedScore = null,
    string? AiFeedbackJson = null,
    string? GradingStatus = null,
    string? GradedBy = null,
    IReadOnlyList<StudentAnswerAttachmentDto>? Attachments = null);

public sealed record StudentAnswerAttachmentDto(
    Guid AttachmentId,
    string FileName,
    string OriginalName,
    string ContentType,
    long SizeBytes,
    string Url,
    string? PreviewUrl);

public sealed record SaveStudentAnswerInput(
    Guid? SelectedOptionId,
    string? AnswerText = null);

public sealed record StudentAttemptResultDto(
    Guid AttemptId,
    Guid ExamId,
    string ExamTitle,
    string Status,
    decimal? Score,
    decimal? TotalScore,
    int? CorrectCount,
    int? WrongCount,
    int? UnansweredCount,
    int TotalQuestions,
    DateTime StartedAt,
    DateTime? SubmittedAt,
    int? DurationSeconds,
    int ViolationCount = 0,
    string SessionStatus = "SUBMITTED",
    string? SubmitReason = null,
    bool AllStudentsCompleted = false,
    bool CanViewScore = false,
    IReadOnlyList<StudentQuestionResultDto>? Questions = null,
    string? TeacherFeedback = null);

public sealed record StudentQuestionResultDto(
    Guid QuestionId, int OrderIndex, string QuestionType, string Content, decimal Score,
    IReadOnlyList<StudentChoiceDto> Choices, Guid? SelectedOptionId, string? AnswerText,
    decimal? EarnedScore, IReadOnlyList<Guid>? CorrectOptionIds, bool? IsCorrect,
    string? Feedback = null,
    IReadOnlyList<StudentEssayStepResultDto>? Steps = null,
    IReadOnlyList<StudentReviewFileDto>? Files = null,
    PublishedVisualDto? Visual = null);

public sealed record StudentReviewFileDto(
    Guid AttachmentId,
    string OriginalName,
    string ContentType,
    string Kind,
    string Url,
    string? PreviewUrl,
    IReadOnlyList<AttemptAnnotationLayerDto> Layers);

public sealed record StudentEssayStepResultDto(
    int StepNumber,
    string? StepName,
    string Description,
    string Status,
    decimal? AwardedScore,
    decimal? MaxScore,
    string? Feedback,
    string? Evidence,
    bool ConsequentialError);

