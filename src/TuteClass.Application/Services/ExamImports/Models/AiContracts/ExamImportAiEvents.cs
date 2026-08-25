namespace TuteClass.Application.Services.ExamImports.Models.AiContracts;

public sealed record ExamImportProgressEvent(
    string EventId,
    Guid JobId,
    int Progress,
    string? CurrentStage,
    DateTime Timestamp);

public sealed record ExamImportCompletedEvent(
    string EventId,
    Guid JobId,
    string? PreviewBucket,
    string? PreviewKey,
    string? ResultBucket,
    string? ResultKey,
    int Progress,
    DateTime Timestamp);

public sealed record ExamImportFailedEvent(
    string EventId,
    Guid JobId,
    string ErrorCode,
    string ErrorMessage,
    DateTime Timestamp);
