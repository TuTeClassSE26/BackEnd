using System.Text.Json.Serialization;

namespace TuteClass.Application.Services.Assignments.Models.AiContracts;

public sealed record EssayGradingBatchQueueMessage(
    [property: JsonPropertyName("schema_version")] int SchemaVersion,
    [property: JsonPropertyName("message_id")] Guid MessageId,
    [property: JsonPropertyName("job_id")] Guid JobId,
    [property: JsonPropertyName("job_type")] string JobType,
    [property: JsonPropertyName("submission_id")] string SubmissionId,
    [property: JsonPropertyName("question_id")] string QuestionId,
    [property: JsonPropertyName("subject")] string? Subject,
    [property: JsonPropertyName("grade")] int? Grade,
    [property: JsonPropertyName("max_possible_score")] decimal MaxPossibleScore,
    [property: JsonPropertyName("question_text")] string QuestionText,
    [property: JsonPropertyName("student_work")] EssayGradingStudentWork StudentWork,
    [property: JsonPropertyName("rubric")] string? Rubric = null,
    [property: JsonPropertyName("reference_method")] object? ReferenceMethod = null);

public sealed record SubmissionEssayGradingQueueMessage(
    [property: JsonPropertyName("schema_version")] int SchemaVersion,
    [property: JsonPropertyName("message_id")] Guid MessageId,
    [property: JsonPropertyName("job_id")] Guid JobId,
    [property: JsonPropertyName("job_type")] string JobType,
    [property: JsonPropertyName("assignment_id")] Guid AssignmentId,
    [property: JsonPropertyName("submission_id")] string SubmissionId,
    [property: JsonPropertyName("subject")] string? Subject,
    [property: JsonPropertyName("grade")] int? Grade,
    [property: JsonPropertyName("questions")] IReadOnlyList<SubmissionEssayGradingQuestionItem> Questions);

public sealed record SubmissionEssayGradingQuestionItem(
    [property: JsonPropertyName("question_id")] string QuestionId,
    [property: JsonPropertyName("max_possible_score")] decimal MaxPossibleScore,
    [property: JsonPropertyName("question_text")] string QuestionText,
    [property: JsonPropertyName("student_work")] EssayGradingStudentWork StudentWork,
    [property: JsonPropertyName("rubric")] string? Rubric = null,
    [property: JsonPropertyName("reference_method")] object? ReferenceMethod = null);

public sealed record EssayGradingStudentWork(
    [property: JsonPropertyName("submission_id")] string SubmissionId,
    [property: JsonPropertyName("question_id")] string QuestionId,
    [property: JsonPropertyName("overall_ocr_confidence")] decimal? OverallOcrConfidence,
    [property: JsonPropertyName("steps")] IReadOnlyList<EssayGradingStudentWorkStep>? Steps);

public sealed record EssayGradingStudentWorkStep(
    [property: JsonPropertyName("step_index")] int StepIndex,
    [property: JsonPropertyName("raw_text")] string RawText,
    [property: JsonPropertyName("latex_content")] string? LatexContent,
    [property: JsonPropertyName("confidence")] decimal? Confidence);

public sealed record PythonRubricBreakdownItem(
    [property: JsonPropertyName("step_index")] int StepIndex,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("deduction")] decimal Deduction,
    [property: JsonPropertyName("feedback")] string? Feedback,
    [property: JsonPropertyName("matched_rubric_step_id")] object? MatchedRubricStepId,
    [property: JsonPropertyName("awarded_score")] decimal? AwardedScore = null,
    [property: JsonPropertyName("max_score")] decimal? MaxScore = null,
    [property: JsonPropertyName("matched_key_step_id")] string? MatchedKeyStepId = null,
    [property: JsonPropertyName("matched_method_id")] string? MatchedMethodId = null,
    [property: JsonPropertyName("consequential_error")] bool ConsequentialError = false,
    [property: JsonPropertyName("is_first_meaningful_error")] bool IsFirstMeaningfulError = false,
    [property: JsonPropertyName("step_name")] string? StepName = null,
    [property: JsonPropertyName("errors")] IReadOnlyList<StepErrorDto>? Errors = null,
    [property: JsonPropertyName("teacher_verified")] bool TeacherVerified = false);

public sealed record SubmissionGradedQuestionItem(
    [property: JsonPropertyName("question_id")] Guid QuestionId,
    [property: JsonPropertyName("score")] decimal Score,
    [property: JsonPropertyName("suggested_score")] decimal SuggestedScore,
    [property: JsonPropertyName("max_possible_score")] decimal MaxPossibleScore,
    [property: JsonPropertyName("max_score")] decimal MaxScore,
    [property: JsonPropertyName("feedback")] string? Feedback,
    [property: JsonPropertyName("rubric_breakdown")] string? RubricBreakdown,
    [property: JsonPropertyName("step_alignment_details")] string? StepAlignmentDetails,
    [property: JsonPropertyName("review_status")] string? ReviewStatus,
    [property: JsonPropertyName("teacher_review_reasons")] IReadOnlyList<string>? TeacherReviewReasons,
    [property: JsonPropertyName("step_evaluations")] IReadOnlyList<StepEvaluationDto>? StepEvaluations)
{
    public decimal EffectiveScore => Score > 0 ? Score : SuggestedScore;
    public decimal EffectiveMaxScore => MaxPossibleScore > 0 ? MaxPossibleScore : MaxScore;
}

public sealed record SubmissionGradingCompletedEvent(
    [property: JsonPropertyName("event_id")] Guid EventId,
    [property: JsonPropertyName("job_id")] Guid JobId,
    [property: JsonPropertyName("submission_id")] Guid SubmissionId,
    [property: JsonPropertyName("student_id")] string? StudentId,
    [property: JsonPropertyName("total_score")] decimal TotalScore,
    [property: JsonPropertyName("total_max_score")] decimal TotalMaxScore,
    [property: JsonPropertyName("overall_feedback")] string? OverallFeedback,
    [property: JsonPropertyName("graded_questions")] IReadOnlyList<SubmissionGradedQuestionItem> GradedQuestions,
    [property: JsonPropertyName("failed_questions")] IReadOnlyList<SubmissionFailedQuestionItem>? FailedQuestions = null);

/// <summary>A question the AI could not grade while the rest of the submission succeeded.</summary>
public sealed record SubmissionFailedQuestionItem(
    [property: JsonPropertyName("question_id")] Guid QuestionId,
    [property: JsonPropertyName("error_code")] string? ErrorCode,
    [property: JsonPropertyName("error_message")] string? ErrorMessage);

public sealed record SubmissionGradingFailedEvent(
    [property: JsonPropertyName("schema_version")] int? SchemaVersion,
    [property: JsonPropertyName("event_id")] Guid? EventId,
    [property: JsonPropertyName("job_id")] Guid? JobId,
    [property: JsonPropertyName("submission_id")] Guid? SubmissionId,
    [property: JsonPropertyName("student_id")] string? StudentId,
    [property: JsonPropertyName("error_code")] string? ErrorCode,
    [property: JsonPropertyName("error_message")] string? ErrorMessage,
    [property: JsonPropertyName("occurred_at")] DateTime? OccurredAt);

public sealed record RubricBatchFailedEvent(
    [property: JsonPropertyName("batch_job_id")] Guid? BatchJobId,
    [property: JsonPropertyName("job_id")] Guid? JobId,
    [property: JsonPropertyName("assignment_id")] Guid? AssignmentId,
    [property: JsonPropertyName("status")] string? Status,
    [property: JsonPropertyName("error_code")] string? ErrorCode,
    [property: JsonPropertyName("error_message")] string? ErrorMessage,
    [property: JsonPropertyName("created_at")] DateTime? CreatedAt);
