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
    [property: JsonPropertyName("student_work")] EssayGradingStudentWork StudentWork);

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
