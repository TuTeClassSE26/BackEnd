using System.Text.Json;
using System.Text.Json.Serialization;

namespace TuteClass.Application.Services.Assignments.Models.AiContracts;

public static class DocumentPreviewAiContract
{
    public const int SchemaVersion = 1;
    public const string JobType = "ai.document.process";
    public const string EventType = "DocumentPreviewRequested";

    public const string RequestedRoutingKey = "document.preview.requested.v1";
    public const string CompletedRoutingKey = "document.preview.completed.v1";
    public const string FailedRoutingKey = "document.preview.failed.v1";
    public const string EventBindingPattern = "document.preview.*.v1";

    public static readonly JsonSerializerOptions JsonOptions = ExamImportAiContract.JsonOptions;

    public static string Serialize(DocumentPreviewAiCommand command)
        => JsonSerializer.Serialize(command, JsonOptions);
}

public sealed record DocumentPreviewAiCommand(
    [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
    [property: JsonPropertyName("messageId")] Guid MessageId,
    [property: JsonPropertyName("jobId")] Guid JobId,
    [property: JsonPropertyName("jobType")] string JobType,
    [property: JsonPropertyName("correlationId")] string? CorrelationId,
    [property: JsonPropertyName("requestedAt")] DateTime RequestedAt,
    [property: JsonPropertyName("bucket")] string Bucket,
    [property: JsonPropertyName("sourceKey")] string SourceKey,
    [property: JsonPropertyName("previewKey")] string PreviewKey);
