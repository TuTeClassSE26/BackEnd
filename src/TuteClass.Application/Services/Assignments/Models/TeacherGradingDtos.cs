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
