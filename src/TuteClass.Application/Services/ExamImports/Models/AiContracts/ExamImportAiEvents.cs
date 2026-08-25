using System.Text.Json.Serialization;

namespace TuteClass.Application.Services.ExamImports.Models.AiContracts;

public sealed record ExamImportProgressEvent(
    [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
    [property: JsonPropertyName("eventId")] Guid EventId,
    [property: JsonPropertyName("jobId")] Guid JobId,
    [property: JsonPropertyName("correlationId")] string? CorrelationId,
    [property: JsonPropertyName("documentId")] Guid DocumentId,
    [property: JsonPropertyName("occurredAt")] DateTime OccurredAt,
    [property: JsonPropertyName("stage")] string Stage,
    [property: JsonPropertyName("progressPercent")] int? ProgressPercent);

public sealed record ExamImportCompletedEvent(
    [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
    [property: JsonPropertyName("eventId")] Guid EventId,
    [property: JsonPropertyName("jobId")] Guid JobId,
    [property: JsonPropertyName("correlationId")] string? CorrelationId,
    [property: JsonPropertyName("documentId")] Guid DocumentId,
    [property: JsonPropertyName("occurredAt")] DateTime OccurredAt,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("result")] ExamImportObjectStorageReference Result,
    [property: JsonPropertyName("preview")] ExamImportObjectStorageReference Preview,
    [property: JsonPropertyName("issueSummary")] ExamImportIssueSummary IssueSummary);

public sealed record ExamImportFailedEvent(
    [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
    [property: JsonPropertyName("eventId")] Guid EventId,
    [property: JsonPropertyName("jobId")] Guid JobId,
    [property: JsonPropertyName("correlationId")] string? CorrelationId,
    [property: JsonPropertyName("documentId")] Guid DocumentId,
    [property: JsonPropertyName("occurredAt")] DateTime OccurredAt,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("errorCode")] string ErrorCode,
    [property: JsonPropertyName("errorMessage")] string ErrorMessage,
    [property: JsonPropertyName("retryable")] bool Retryable);

public sealed record ExamImportIssueSummary(
    [property: JsonPropertyName("low")] int Low,
    [property: JsonPropertyName("medium")] int Medium,
    [property: JsonPropertyName("high")] int High,
    [property: JsonPropertyName("critical")] int Critical);
