using System.Text.Json;
using System.Text.Json.Serialization;

namespace TuteClass.Application.Services.Assignments.Models.AiContracts;

public static class EssayGradingAiContract
{
    public const int SchemaVersion = 1;
    public const string JobType = "ai.essay.grading";

    public const string RequestedRoutingKey = "essay.grading.requested.v1";
    public const string ProgressRoutingKey = "essay.grading.progressed.v1";
    public const string CompletedRoutingKey = "essay.grading.completed.v1";
    public const string FailedRoutingKey = "essay.grading.failed.v1";
    public const string SubmissionGradingCompletedRoutingKey = "submission.grading.completed.v1";
    public const string SubmissionGradingFailedRoutingKey = "submission.grading.failed.v1";
    public const string EventBindingPattern = "essay.grading.*.v1";

    public const string RubricBatchRequestedRoutingKey = "rubric.generate.batch";
    public const string RubricBatchCompletedRoutingKey = "rubric.generate.batch.completed";
    public const string RubricBatchFailedRoutingKey = "rubric.generate.batch.failed";

    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true
    };

    public static string Serialize<T>(T obj)
        => JsonSerializer.Serialize(obj, JsonOptions);

    public static T? Deserialize<T>(string json)
        => JsonSerializer.Deserialize<T>(json, JsonOptions);
}

public sealed record RubricBatchCompletedEventItem(
    [property: JsonPropertyName("questionId")] string QuestionId,
    [property: JsonPropertyName("rubricId")] string? RubricId,
    [property: JsonPropertyName("isOfficial")] bool IsOfficial,
    [property: JsonPropertyName("coreConcept")] string? CoreConcept,
    [property: JsonPropertyName("finalAnswer")] string? FinalAnswer,
    [property: JsonPropertyName("strategySteps")] IReadOnlyList<string>? StrategySteps,
    [property: JsonPropertyName("commonPitfalls")] IReadOnlyList<string>? CommonPitfalls,
    [property: JsonPropertyName("methods")] IReadOnlyList<SolutionMethodAiDto>? Methods,
    [property: JsonPropertyName("solutionMethod")] SolutionMethodAiDto? SolutionMethod = null,
    [property: JsonPropertyName("reviewWarnings")] IReadOnlyList<string>? ReviewWarnings = null);

public sealed record RubricBatchCompletedEvent(
    [property: JsonPropertyName("eventId")] Guid EventId,
    [property: JsonPropertyName("batchJobId")] Guid BatchJobId,
    [property: JsonPropertyName("jobId")] Guid? JobId,
    [property: JsonPropertyName("assignmentId")] Guid? AssignmentId,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("totalCount")] int TotalCount,
    [property: JsonPropertyName("successCount")] int SuccessCount,
    [property: JsonPropertyName("rubrics")] IReadOnlyList<RubricBatchCompletedEventItem> Rubrics,
    [property: JsonPropertyName("failedQuestions")] IReadOnlyList<RubricBatchFailedQuestion>? FailedQuestions = null);

/// <summary>A question whose rubric could not be generated while the rest of the batch succeeded.</summary>
public sealed record RubricBatchFailedQuestion(
    [property: JsonPropertyName("questionId")] string? QuestionId,
    [property: JsonPropertyName("errorCode")] string? ErrorCode,
    [property: JsonPropertyName("errorMessage")] string? ErrorMessage);

