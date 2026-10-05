using System.Text.Json.Serialization;

namespace TuteClass.Application.Services.Assignments.Models.AiContracts;

public sealed record EssayGradingAiCommand(
    [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
    [property: JsonPropertyName("jobId")] Guid JobId,
    [property: JsonPropertyName("attemptId")] Guid AttemptId,
    [property: JsonPropertyName("studentId")] Guid StudentId,
    [property: JsonPropertyName("assignmentId")] Guid AssignmentId,
    [property: JsonPropertyName("questionId")] Guid QuestionId,
    [property: JsonPropertyName("questionText")] string QuestionText,
    [property: JsonPropertyName("studentAnswer")] string StudentAnswer,
    [property: JsonPropertyName("maxScore")] decimal MaxScore,
    [property: JsonPropertyName("rubric")] string? Rubric,
    [property: JsonPropertyName("subject")] string? Subject,
    [property: JsonPropertyName("grade")] int? Grade,
    [property: JsonPropertyName("occurredAt")] DateTime OccurredAt);

public sealed record EssayGradingProgressEvent(
    [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
    [property: JsonPropertyName("eventId")] Guid EventId,
    [property: JsonPropertyName("jobId")] Guid JobId,
    [property: JsonPropertyName("attemptId")] Guid AttemptId,
    [property: JsonPropertyName("questionId")] Guid QuestionId,
    [property: JsonPropertyName("stage")] string Stage,
    [property: JsonPropertyName("progressPercent")] int ProgressPercent,
    [property: JsonPropertyName("occurredAt")] DateTime OccurredAt);

public sealed record EssayGradingCompletedEvent(
    [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
    [property: JsonPropertyName("eventId")] Guid EventId,
    [property: JsonPropertyName("jobId")] Guid JobId,
    [property: JsonPropertyName("attemptId")] Guid AttemptId,
    [property: JsonPropertyName("questionId")] Guid QuestionId,
    [property: JsonPropertyName("score")] decimal Score,
    [property: JsonPropertyName("feedback")] string Feedback,
    [property: JsonPropertyName("rubricBreakdown")] string? RubricBreakdown,
    [property: JsonPropertyName("stepAlignmentDetails")] string? StepAlignmentDetails,
    [property: JsonPropertyName("occurredAt")] DateTime OccurredAt);

public sealed record EssayGradingFailedEvent(
    [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
    [property: JsonPropertyName("eventId")] Guid EventId,
    [property: JsonPropertyName("jobId")] Guid JobId,
    [property: JsonPropertyName("attemptId")] Guid AttemptId,
    [property: JsonPropertyName("questionId")] Guid QuestionId,
    [property: JsonPropertyName("errorCode")] string ErrorCode,
    [property: JsonPropertyName("errorMessage")] string ErrorMessage,
    [property: JsonPropertyName("occurredAt")] DateTime OccurredAt);
