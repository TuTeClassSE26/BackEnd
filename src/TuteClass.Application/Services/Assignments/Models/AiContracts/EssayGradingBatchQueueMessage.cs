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

public sealed record SubmissionGradedQuestionItem(
    [property: JsonPropertyName("question_id")] Guid QuestionId,
    [property: JsonPropertyName("max_score")] decimal MaxScore,
    [property: JsonPropertyName("suggested_score")] decimal SuggestedScore,
    [property: JsonPropertyName("review_status")] string? ReviewStatus,
    [property: JsonPropertyName("teacher_review_reasons")] IReadOnlyList<string>? TeacherReviewReasons,
    [property: JsonPropertyName("step_evaluations")] IReadOnlyList<StepEvaluationDto>? StepEvaluations);

public sealed record SubmissionGradingCompletedEvent(
    [property: JsonPropertyName("event_id")] Guid EventId,
    [property: JsonPropertyName("job_id")] Guid JobId,
    [property: JsonPropertyName("submission_id")] Guid SubmissionId,
    [property: JsonPropertyName("assignment_id")] Guid? AssignmentId,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("total_questions")] int TotalQuestions,
    [property: JsonPropertyName("graded_questions")] IReadOnlyList<SubmissionGradedQuestionItem> GradedQuestions);
