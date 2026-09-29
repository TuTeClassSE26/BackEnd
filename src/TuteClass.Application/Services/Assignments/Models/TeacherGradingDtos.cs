using TuteClass.Application.Services.Assignments.Models.AiContracts;

namespace TuteClass.Application.Services.Assignments.Models;

public sealed record SingleQuestionAiEvaluationResultDto(
    Guid AttemptId,
    Guid QuestionId,
    decimal SuggestedScore,
    decimal MaxPossibleScore,
    string ReviewStatus,
    string? DetectedMethodName,
    IReadOnlyList<StepEvaluationDto> StepEvaluations,
    IReadOnlyList<string>? TeacherReviewReasons);

public sealed record SubmissionAiEvaluationResultDto(
    Guid AttemptId,
    int TotalQuestions,
    IReadOnlyList<SingleQuestionAiEvaluationResultDto> QuestionResults);

public sealed record ConfirmGradeAnswerInput(
    decimal FinalScore,
    string? FeedbackComment,
    string? GradedBy);

public sealed record BatchClassAiGradingResultDto(
    Guid AssignmentId,
    int TotalSubmissionsQueued,
    int TotalEssayQuestionsQueued);

public sealed record TeacherAssignmentGradingDto(
    Guid AssignmentId,
    Guid ClassId,
    string Title,
    string ClassName,
    DateTime? Deadline,
    decimal TotalScore,
    Guid? ImportJobId,
    IReadOnlyList<TeacherGradingQuestionDto> Questions,
    IReadOnlyList<TeacherGradingStudentDto> Students,
    IReadOnlyDictionary<string, string>? FigureUrls = null,
    IReadOnlyDictionary<string, string>? FigurePreviewUrls = null);

public sealed record TeacherGradingQuestionDto(
    Guid QuestionId,
    string QuestionType,
    string Content,
    decimal Score,
    IReadOnlyList<TeacherGradingOptionDto> Options,
    string? CorrectOptionLabel);

public sealed record TeacherGradingOptionDto(
    Guid OptionId,
    string Label,
    string Content,
    bool IsCorrect,
    int OrderIndex);

public sealed record TeacherGradingStudentDto(
    Guid StudentId,
    Guid AttemptId,
    string Name,
    string Status,
    DateTime? SubmittedAt,
    string? GeneralComment,
    IReadOnlyList<TeacherGradingAnswerDto> Answers);

public sealed record TeacherGradingAnswerDto(
    Guid QuestionId,
    Guid? SelectedOptionId,
    string? SelectedOptionLabel,
    string? AnswerText,
    decimal? Score,
    string? Comment,
    IReadOnlyList<TeacherGradingAttachmentDto> Attachments,
    decimal? AiSuggestedScore = null,
    string? AiFeedbackJson = null,
    string? GradingStatus = null,
    string? GradedBy = null);

public sealed record TeacherGradingAttachmentDto(
    Guid AttachmentId,
    string FileName,
    string OriginalName,
    string ContentType,
    string Kind,
    string Url,
    string? PreviewUrl,
    int PageCount);

public sealed record SaveTeacherAttemptGradesInput(
    string? GeneralComment,
    IReadOnlyList<SaveTeacherQuestionGradeInput> QuestionGrades);

public sealed record SaveTeacherQuestionGradeInput(
    Guid QuestionId,
    decimal? Score,
    string? Comment,
    decimal? AiSuggestedScore = null,
    string? AiFeedbackJson = null,
    string? GradingStatus = null,
    string? GradedBy = null);

public sealed record TeacherAttemptGradeResultDto(
    Guid AttemptId,
    string Status,
    decimal? Score,
    decimal TotalScore);

public sealed record UnpublishExamResultDto(
    Guid AssignmentId,
    Guid JobId,
    Guid ClassId,
    string AssignmentStatus,
    string JobStatus);

