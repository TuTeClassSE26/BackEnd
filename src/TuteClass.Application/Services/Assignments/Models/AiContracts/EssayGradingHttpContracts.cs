using System.Text.Json;
using System.Text.Json.Serialization;

namespace TuteClass.Application.Services.Assignments.Models.AiContracts;

// ─────────────────────────────────────────────────────────────────────────────
// REQUEST DTOs (gửi đến AI Service)
// Giữ snake_case — Pydantic đọc snake_case mặc định (populate_by_name=True)
// ─────────────────────────────────────────────────────────────────────────────

public sealed record SingleQuestionGradingRequest(
    [property: JsonPropertyName("submission_id")] string SubmissionId,
    [property: JsonPropertyName("question_id")] string QuestionId,
    [property: JsonPropertyName("raw_problem")] string RawProblem,
    [property: JsonPropertyName("max_score")] decimal MaxScore,
    [property: JsonPropertyName("student_answer_text")] string? StudentAnswerText,
    [property: JsonPropertyName("student_steps")] IReadOnlyList<string>? StudentSteps = null,
    [property: JsonPropertyName("reference_method")] object? ReferenceMethod = null);

public sealed record SubmissionQuestionGradingItem(
    [property: JsonPropertyName("submission_id")] string SubmissionId,
    [property: JsonPropertyName("question_id")] string QuestionId,
    [property: JsonPropertyName("raw_problem")] string RawProblem,
    [property: JsonPropertyName("max_score")] decimal MaxScore,
    [property: JsonPropertyName("student_answer_text")] string? StudentAnswerText,
    [property: JsonPropertyName("student_steps")] IReadOnlyList<string>? StudentSteps = null,
    [property: JsonPropertyName("reference_method")] object? ReferenceMethod = null);

public sealed record SubmissionQuestionsGradingRequest(
    [property: JsonPropertyName("submission_id")] string SubmissionId,
    [property: JsonPropertyName("questions")] IReadOnlyList<SubmissionQuestionGradingItem> Questions);

public sealed record GenerateRubricAiRequest(
    [property: JsonPropertyName("question_content")] string QuestionContent,
    [property: JsonPropertyName("max_score")] decimal MaxScore,
    [property: JsonPropertyName("session_info")] object? SessionInfo = null,
    [property: JsonPropertyName("teacher_feedback")] string? TeacherFeedback = null,
    [property: JsonPropertyName("current_rubric")] object? CurrentRubric = null,
    [property: JsonPropertyName("raw_solution")] string? RawSolution = null,
    [property: JsonPropertyName("existing_solution_key")] string? ExistingSolutionKey = null,
    [property: JsonPropertyName("question_id"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? QuestionId = null,
    // RAG scope: only this teacher's confirmed rubrics (plus shared knowledge) are used as references.
    [property: JsonPropertyName("owner_teacher_id"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? OwnerTeacherId = null,
    // Whole assignment's score: the AI service sizes the question by its share of it.
    [property: JsonPropertyName("total_score"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? TotalScore = null);

public sealed record StudentOcrAiRequest(
    [property: JsonPropertyName("image_url")] string? ImageUrl,
    [property: JsonPropertyName("image_base64")] string? ImageBase64 = null,
    [property: JsonPropertyName("question_id")] string? QuestionId = null);

public sealed record IngestOfficialRubricAiRequest(
    [property: JsonPropertyName("question_id")] string QuestionId,
    [property: JsonPropertyName("raw_problem")] string RawProblem,
    [property: JsonPropertyName("is_official")] bool IsOfficial = true,
    [property: JsonPropertyName("official_solution")] string? OfficialSolution = null,
    [property: JsonPropertyName("subject")] string? Subject = null,
    [property: JsonPropertyName("grade")] int? Grade = null,
    [property: JsonPropertyName("topic")] string? Topic = null,
    [property: JsonPropertyName("sub_topic")] string? SubTopic = null,
    [property: JsonPropertyName("rubric")] object? Rubric = null,
    // The indexed rubric is reused only for this teacher.
    [property: JsonPropertyName("owner_teacher_id"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? OwnerTeacherId = null);


// ─────────────────────────────────────────────────────────────────────────────
// RESPONSE DTOs (nhận từ AI Service)
// Dùng camelCase — AI Service bật serialize_by_alias + alias_generator=to_camel
// ─────────────────────────────────────────────────────────────────────────────

public sealed record StepErrorDto(
    [property: JsonPropertyName("errorId")] string ErrorId,
    [property: JsonPropertyName("errorCode")] string ErrorCode,
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("evidence")] string Evidence,
    [property: JsonPropertyName("expectedCorrection")] string? ExpectedCorrection = null,
    [property: JsonPropertyName("rootErrorId")] string? RootErrorId = null,
    [property: JsonPropertyName("confidence")] decimal? Confidence = null,
    [property: JsonPropertyName("verificationStatus")] string VerificationStatus = "AI_DETECTED",
    [property: JsonPropertyName("teacherNote")] string? TeacherNote = null);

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
    [property: JsonPropertyName("confidence")] decimal? Confidence,
    [property: JsonPropertyName("awardedScore")] decimal? AwardedScore = null,
    [property: JsonPropertyName("maxScore")] decimal? MaxScore = null,
    [property: JsonPropertyName("matchedMethodId")] string? MatchedMethodId = null,
    [property: JsonPropertyName("stepName")] string? StepName = null,
    [property: JsonPropertyName("errors")] IReadOnlyList<StepErrorDto>? Errors = null,
    [property: JsonPropertyName("teacherVerified")] bool TeacherVerified = false);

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
    [property: JsonPropertyName("latencyMs")] long? LatencyMs = null,
    [property: JsonPropertyName("detectedAlternativeMethod")] bool? DetectedAlternativeMethod = null,
    [property: JsonPropertyName("detectedMethodId")] string? DetectedMethodId = null,
    [property: JsonPropertyName("referenceId")] string? ReferenceId = null,
    [property: JsonPropertyName("referenceVersion")] int? ReferenceVersion = null,
    [property: JsonPropertyName("overallFeedback")] string? OverallFeedback = null,
    [property: JsonPropertyName("isAutoGeneratedRubric")] bool? IsAutoGeneratedRubric = null,
    [property: JsonPropertyName("warningMessage")] string? WarningMessage = null,
    [property: JsonPropertyName("lessonContext")] JsonElement? LessonContext = null,
    [property: JsonPropertyName("estimatedCostUsd")] decimal? EstimatedCostUsd = null,
    [property: JsonPropertyName("createdAt")] DateTimeOffset? CreatedAt = null);

public sealed record SingleQuestionGradingResponse(
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("submissionId")] string SubmissionId,
    [property: JsonPropertyName("questionId")] string QuestionId,
    [property: JsonPropertyName("result")] QuestionGradingEvaluationResult Result);

public sealed record SubmissionQuestionGradingResultItem(
    [property: JsonPropertyName("questionId")] string QuestionId,
    [property: JsonPropertyName("maxPossibleScore")] decimal MaxPossibleScore,
    [property: JsonPropertyName("suggestedScore")] decimal SuggestedScore,
    [property: JsonPropertyName("reviewStatus")] string ReviewStatus,
    [property: JsonPropertyName("stepEvaluations")] IReadOnlyList<StepEvaluationDto> StepEvaluations,
    [property: JsonPropertyName("teacherReviewReasons")] IReadOnlyList<string>? TeacherReviewReasons,
    [property: JsonPropertyName("detectedAlternativeMethod")] bool? DetectedAlternativeMethod = null,
    [property: JsonPropertyName("detectedMethodId")] string? DetectedMethodId = null,
    [property: JsonPropertyName("referenceId")] string? ReferenceId = null,
    [property: JsonPropertyName("referenceVersion")] int? ReferenceVersion = null,
    [property: JsonPropertyName("overallFeedback")] string? OverallFeedback = null,
    [property: JsonPropertyName("isAutoGeneratedRubric")] bool? IsAutoGeneratedRubric = null,
    [property: JsonPropertyName("warningMessage")] string? WarningMessage = null,
    [property: JsonPropertyName("lessonContext")] JsonElement? LessonContext = null,
    [property: JsonPropertyName("estimatedCostUsd")] decimal? EstimatedCostUsd = null,
    [property: JsonPropertyName("createdAt")] DateTimeOffset? CreatedAt = null,
    [property: JsonPropertyName("detectedMethodName")] string? DetectedMethodName = null,
    [property: JsonPropertyName("methodMatchConfidence")] decimal? MethodMatchConfidence = null,
    [property: JsonPropertyName("tier1FullyResolved")] bool? Tier1FullyResolved = null,
    [property: JsonPropertyName("llmAdjudicationUsed")] bool? LlmAdjudicationUsed = null,
    [property: JsonPropertyName("tokenUsage")] int? TokenUsage = null,
    [property: JsonPropertyName("latencyMs")] long? LatencyMs = null);

public sealed record SubmissionQuestionsGradingResponse(
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("submissionId")] string SubmissionId,
    [property: JsonPropertyName("totalQuestions")] int TotalQuestions,
    [property: JsonPropertyName("results")] IReadOnlyList<SubmissionQuestionGradingResultItem> Results);

public sealed record SemanticCheckpointAiDto(
    [property: JsonPropertyName("stepOrder")] int StepOrder,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("expectedOutcome")] string ExpectedOutcome,
    [property: JsonPropertyName("isMandatory")] bool IsMandatory = true,
    [property: JsonPropertyName("relativeWeight")] decimal? RelativeWeight = null,
    [property: JsonPropertyName("maxScore")] decimal? MaxScore = null,
    [property: JsonPropertyName("criteria")] string? Criteria = null,
    [property: JsonPropertyName("solutionKey")] string? SolutionKey = null,
    [property: JsonPropertyName("description")] string? Description = null);

public sealed record SolutionMethodAiDto(
    [property: JsonPropertyName("methodId")] string? MethodId = null,
    [property: JsonPropertyName("methodName")] string? MethodName = null,
    [property: JsonPropertyName("isPrimary")] bool IsPrimary = true,
    [property: JsonPropertyName("checkpoints")] IReadOnlyList<SemanticCheckpointAiDto>? Checkpoints = null);

public sealed record GenerateRubricAiResponse(
    [property: JsonPropertyName("questionId")] string? QuestionId,
    [property: JsonPropertyName("rawProblem")] string? RawProblem,
    [property: JsonPropertyName("matchedChunkId")] string? MatchedChunkId,
    [property: JsonPropertyName("similarityScore")] decimal? SimilarityScore,
    [property: JsonPropertyName("coreConcept")] string? CoreConcept,
    [property: JsonPropertyName("finalAnswer")] string? FinalAnswer,
    [property: JsonPropertyName("solutionMethod")] SolutionMethodAiDto? SolutionMethod,
    [property: JsonPropertyName("methods")] IReadOnlyList<SolutionMethodAiDto>? Methods = null,
    [property: JsonPropertyName("strategySteps")] IReadOnlyList<string>? StrategySteps = null,
    [property: JsonPropertyName("commonPitfalls")] IReadOnlyList<string>? CommonPitfalls = null,
    [property: JsonPropertyName("reviewWarnings")] IReadOnlyList<string>? ReviewWarnings = null);

public sealed record StudentOcrAiStepDto(
    [property: JsonPropertyName("stepIndex")] int StepIndex,
    [property: JsonPropertyName("rawText")] string RawText,
    [property: JsonPropertyName("latexContent")] string? LatexContent,
    [property: JsonPropertyName("confidence")] decimal? Confidence);

public sealed record StudentOcrAiResponse(
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("rawText")] string? RawText,
    [property: JsonPropertyName("latexContent")] string? LatexContent,
    [property: JsonPropertyName("confidence")] decimal? Confidence,
    [property: JsonPropertyName("studentSteps")] IReadOnlyList<StudentOcrAiStepDto>? StudentSteps);
