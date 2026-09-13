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
    bool AllowViewScore = false);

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
    string? SubmitReason = null);

public sealed record StudentQuestionDto(
    Guid QuestionId,
    int OrderIndex,
    string QuestionType,
    string Content,
    decimal Score,
    IReadOnlyList<StudentChoiceDto> Choices);

public sealed record StudentChoiceDto(
    Guid OptionId,
    string Content,
    int? OrderIndex);

public sealed record StudentSavedAnswerDto(
    Guid QuestionId,
    Guid? SelectedOptionId,
    string? AnswerText);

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
    bool AllowViewScore = false,
    IReadOnlyList<StudentQuestionResultDto>? Questions = null);

public sealed record StudentQuestionResultDto(
    Guid QuestionId, int OrderIndex, string QuestionType, string Content, decimal Score,
    IReadOnlyList<StudentChoiceDto> Choices, Guid? SelectedOptionId, string? AnswerText,
    decimal? EarnedScore, IReadOnlyList<Guid>? CorrectOptionIds, bool? IsCorrect);

