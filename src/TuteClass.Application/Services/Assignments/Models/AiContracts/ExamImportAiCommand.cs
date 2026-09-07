using System.Text.Json.Serialization;

namespace TuteClass.Application.Services.Assignments.Models.AiContracts;

/// <summary>
/// Exact v1 command consumed by AI-Services ExamImportRequested.
/// Keep this shape synchronized with AI-Services/app/schemas/exam_imports.py.
/// </summary>
public sealed record ExamImportAiCommand(
    [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
    [property: JsonPropertyName("messageId")] Guid MessageId,
    [property: JsonPropertyName("jobId")] Guid JobId,
    [property: JsonPropertyName("jobType")] string JobType,
    [property: JsonPropertyName("correlationId")] string? CorrelationId,
    [property: JsonPropertyName("requestedAt")] DateTime RequestedAt,
    [property: JsonPropertyName("documentId")] Guid DocumentId,
    [property: JsonPropertyName("tenantId")] Guid TenantId,
    [property: JsonPropertyName("source")] ExamImportObjectStorageReference Source,
    [property: JsonPropertyName("sourceType")] string SourceType,
    [property: JsonPropertyName("originalFileName")] string OriginalFileName);

public sealed record ExamImportObjectStorageReference(
    [property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("bucket")] string? Bucket = null,
    [property: JsonPropertyName("etag")] string? ETag = null,
    [property: JsonPropertyName("contentType")] string? ContentType = null);
