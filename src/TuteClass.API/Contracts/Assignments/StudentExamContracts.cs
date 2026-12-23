using System.Text.Json.Serialization;

namespace TuteClass.API.Contracts.Assignments;

public sealed record StudentExamSummaryResponse(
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

public sealed record StudentExamDetailResponse(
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

public sealed record StudentAttemptStartResponse(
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

public sealed record StudentAttemptResponse(
    Guid AttemptId,
    Guid ExamId,
    string ExamTitle,
    DateTime StartedAt,
    DateTime ExpiresAt,
    int? DurationMinutes,
    string Status,
    IReadOnlyList<StudentQuestionResponse> Questions,
    IReadOnlyList<StudentSavedAnswerResponse> SavedAnswers,
    int ViolationCount = 0,
    string SessionStatus = "ACTIVE",
    string? SubmitReason = null,
    [property: JsonPropertyName("figureUrls")] IReadOnlyDictionary<string, string>? FigureUrls = null,
    [property: JsonPropertyName("figurePreviewUrls")] IReadOnlyDictionary<string, string>? FigurePreviewUrls = null);

public sealed record StudentQuestionResponse(
    Guid QuestionId,
    int OrderIndex,
    string QuestionType,
    string Content,
    decimal Score,
    IReadOnlyList<StudentChoiceResponse> Choices,
    TuteClass.Application.Services.Assignments.Models.PublishedVisualDto? Visual = null);

public sealed record StudentChoiceResponse(
    Guid OptionId,
    string Content,
    int? OrderIndex);

public sealed record StudentSavedAnswerResponse(
    Guid QuestionId,
    Guid? SelectedOptionId,
    string? AnswerText,
    IReadOnlyList<StudentAnswerAttachmentResponse>? Attachments = null);

public sealed record StudentAnswerAttachmentResponse(
    Guid AttachmentId,
    string FileName,
    string OriginalName,
    string ContentType,
    long SizeBytes,
    string Url,
    string? PreviewUrl);

public sealed record SaveStudentAnswerRequest(
    Guid? SelectedOptionId,
    string? AnswerText = null);

public sealed record StudentAttemptResultResponse(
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
    IReadOnlyList<TuteClass.Application.Services.Assignments.Models.StudentQuestionResultDto>? Questions = null,
    string? TeacherFeedback = null);
