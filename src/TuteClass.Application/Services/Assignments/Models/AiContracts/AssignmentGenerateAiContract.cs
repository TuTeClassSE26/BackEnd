using System.Text.Json;
using System.Text.Json.Serialization;

namespace TuteClass.Application.Services.Assignments.Models.AiContracts;

public static class AssignmentGenerateAiContract
{
    public const int SchemaVersion = 1;
    public const string JobType = "ai.assignment.generate";
    public const string EventType = "AssignmentGenerateRequested";

    public const string RequestedRoutingKey = "ai.assignment.generate.requested";
    public const string ProgressRoutingKey = "ai.assignment.generate.progress";
    public const string CompletedRoutingKey = "ai.assignment.generate.completed";
    public const string FailedRoutingKey = "ai.assignment.generate.failed";
    public const string EventBindingPattern = "ai.assignment.generate.*";

    public static readonly JsonSerializerOptions JsonOptions = ExamImportAiContract.JsonOptions;

    public static string Serialize(AssignmentGenerateAiCommand command)
        => JsonSerializer.Serialize(command, JsonOptions);
}

public sealed record AssignmentGenerateAiCommand(
    [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
    [property: JsonPropertyName("messageId")] Guid MessageId,
    [property: JsonPropertyName("jobId")] Guid JobId,
    [property: JsonPropertyName("jobType")] string JobType,
    [property: JsonPropertyName("correlationId")] string? CorrelationId,
    [property: JsonPropertyName("requestedAt")] DateTime RequestedAt,
    [property: JsonPropertyName("request")] AssignmentGenerateTeacherRequest Request);

public sealed record AssignmentGenerateTeacherRequest(
    [property: JsonPropertyName("subject")] string Subject,
    [property: JsonPropertyName("grade")] int Grade,
    [property: JsonPropertyName("topics")] IReadOnlyList<string> Topics,
    [property: JsonPropertyName("questionCount")] int QuestionCount,
    [property: JsonPropertyName("questionDistribution")] AssignmentGenerateQuestionDistribution QuestionDistribution,
    [property: JsonPropertyName("difficultyDistribution")] AssignmentGenerateDifficultyDistribution DifficultyDistribution,
    [property: JsonPropertyName("totalScore")] decimal TotalScore,
    [property: JsonPropertyName("chapter")] string? Chapter = null,
    [property: JsonPropertyName("questionPlan")] IReadOnlyList<AssignmentGenerateQuestionPlanItem>? QuestionPlan = null);

public sealed record AssignmentGenerateQuestionPlanItem(
    [property: JsonPropertyName("topic")] string Topic,
    [property: JsonPropertyName("questionType")] string QuestionType,
    [property: JsonPropertyName("difficulty")] string Difficulty,
    [property: JsonPropertyName("chapter")] string? Chapter = null,
    [property: JsonPropertyName("lesson")] string? Lesson = null);

public sealed record AssignmentGenerateQuestionDistribution(
    [property: JsonPropertyName("mcq")] int Mcq,
    [property: JsonPropertyName("trueFalse")] int TrueFalse,
    [property: JsonPropertyName("essay")] int Essay);

public sealed record AssignmentGenerateDifficultyDistribution(
    [property: JsonPropertyName("easy")] double Easy,
    [property: JsonPropertyName("medium")] double Medium,
    [property: JsonPropertyName("hard")] double Hard);

public sealed record AssignmentGenerateProgressEvent(
    [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
    [property: JsonPropertyName("messageId")] Guid MessageId,
    [property: JsonPropertyName("jobId")] Guid JobId,
    [property: JsonPropertyName("jobType")] string JobType,
    [property: JsonPropertyName("correlationId")] string? CorrelationId,
    [property: JsonPropertyName("requestedAt")] DateTime RequestedAt,
    [property: JsonPropertyName("completedQuestions")] int CompletedQuestions,
    [property: JsonPropertyName("totalQuestions")] int TotalQuestions,
    [property: JsonPropertyName("stage")] string Stage);

public sealed record AssignmentGenerateCompletedEvent(
    [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
    [property: JsonPropertyName("messageId")] Guid MessageId,
    [property: JsonPropertyName("jobId")] Guid JobId,
    [property: JsonPropertyName("jobType")] string JobType,
    [property: JsonPropertyName("correlationId")] string? CorrelationId,
    [property: JsonPropertyName("requestedAt")] DateTime RequestedAt,
    [property: JsonPropertyName("questions")] IReadOnlyList<JsonElement> Questions);

public sealed record AssignmentGenerateFailedEvent(
    [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
    [property: JsonPropertyName("messageId")] Guid MessageId,
    [property: JsonPropertyName("jobId")] Guid JobId,
    [property: JsonPropertyName("jobType")] string JobType,
    [property: JsonPropertyName("correlationId")] string? CorrelationId,
    [property: JsonPropertyName("requestedAt")] DateTime RequestedAt,
    [property: JsonPropertyName("errorCode")] string ErrorCode,
    [property: JsonPropertyName("errorMessage")] string ErrorMessage);
