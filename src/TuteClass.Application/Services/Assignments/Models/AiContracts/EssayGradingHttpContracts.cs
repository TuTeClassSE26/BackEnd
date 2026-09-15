using System.Text.Json.Serialization;

namespace TuteClass.Application.Services.Assignments.Models.AiContracts;

public sealed record SingleQuestionGradingRequest(
    [property: JsonPropertyName("submissionId")] string SubmissionId,
    [property: JsonPropertyName("questionId")] string QuestionId,
    [property: JsonPropertyName("rawProblem")] string RawProblem,
    [property: JsonPropertyName("maxScore")] decimal MaxScore,
    [property: JsonPropertyName("studentAnswerText")] string? StudentAnswerText,
    [property: JsonPropertyName("studentSteps")] IReadOnlyList<string>? StudentSteps = null,
    [property: JsonPropertyName("referenceMethod")] object? ReferenceMethod = null);

public sealed record StepEvaluationDto(
    [property: JsonPropertyName("stepIndex")] int StepIndex,
    [property: JsonPropertyName("matchedKeyStepId")] string? MatchedKeyStepId,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("isFirstMeaningfulError")] bool IsFirstMeaningfulError,
    [property: JsonPropertyName("consequentialError")] bool ConsequentialError,
    [property: JsonPropertyName("deduction")] decimal Deduction,
    [property: JsonPropertyName("feedback")] string? Feedback,
    [property: JsonPropertyName("verifierType")] string? VerifierType,
    [property: JsonPropertyName("evidence")] string? Evidence,
    [property: JsonPropertyName("confidence")] decimal? Confidence);

public sealed record QuestionGradingEvaluationResult(
    [property: JsonPropertyName("detectedMethodName")] string? DetectedMethodName,
    [property: JsonPropertyName("methodMatchConfidence")] decimal? MethodMatchConfidence,
    [property: JsonPropertyName("maxPossibleScore")] decimal MaxPossibleScore,
    [property: JsonPropertyName("suggestedScore")] decimal SuggestedScore,
    [property: JsonPropertyName("reviewStatus")] string ReviewStatus,
    [property: JsonPropertyName("stepEvaluations")] IReadOnlyList<StepEvaluationDto> StepEvaluations,
    [property: JsonPropertyName("teacherReviewReasons")] IReadOnlyList<string>? TeacherReviewReasons,
    [property: JsonPropertyName("tier1FullyResolved")] bool? Tier1FullyResolved,
    [property: JsonPropertyName("llmAdjudicationUsed")] bool? LlmAdjudicationUsed,
    [property: JsonPropertyName("tokenUsage")] int? TokenUsage,
    [property: JsonPropertyName("latencyMs")] long? LatencyMs);

public sealed record SingleQuestionGradingResponse(
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("submissionId")] string SubmissionId,
    [property: JsonPropertyName("questionId")] string QuestionId,
    [property: JsonPropertyName("result")] QuestionGradingEvaluationResult Result);

public sealed record SubmissionQuestionGradingItem(
    [property: JsonPropertyName("submissionId")] string SubmissionId,
    [property: JsonPropertyName("questionId")] string QuestionId,
    [property: JsonPropertyName("rawProblem")] string RawProblem,
    [property: JsonPropertyName("maxScore")] decimal MaxScore,
    [property: JsonPropertyName("studentAnswerText")] string? StudentAnswerText,
    [property: JsonPropertyName("studentSteps")] IReadOnlyList<string>? StudentSteps = null,
    [property: JsonPropertyName("referenceMethod")] object? ReferenceMethod = null);

public sealed record SubmissionQuestionsGradingRequest(
    [property: JsonPropertyName("submissionId")] string SubmissionId,
    [property: JsonPropertyName("questions")] IReadOnlyList<SubmissionQuestionGradingItem> Questions);

public sealed record SubmissionQuestionGradingResultItem(
    [property: JsonPropertyName("questionId")] string QuestionId,
    [property: JsonPropertyName("maxPossibleScore")] decimal MaxPossibleScore,
    [property: JsonPropertyName("suggestedScore")] decimal SuggestedScore,
    [property: JsonPropertyName("reviewStatus")] string ReviewStatus,
    [property: JsonPropertyName("stepEvaluations")] IReadOnlyList<StepEvaluationDto> StepEvaluations,
    [property: JsonPropertyName("teacherReviewReasons")] IReadOnlyList<string>? TeacherReviewReasons);

public sealed record SubmissionQuestionsGradingResponse(
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("submissionId")] string SubmissionId,
    [property: JsonPropertyName("totalQuestions")] int TotalQuestions,
    [property: JsonPropertyName("results")] IReadOnlyList<SubmissionQuestionGradingResultItem> Results);
