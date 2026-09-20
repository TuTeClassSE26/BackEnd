namespace TuteClass.API.Contracts.Assignments;

public sealed record ExamImportJobStatusResponse(
    Guid JobId,
    string Status,
    int Progress,
    string? CurrentStage,
    bool PreviewAvailable,
    DateTime? CompletedAt,
    ExamImportJobErrorResponse? Error);

public sealed record ExamImportJobErrorResponse(
    string Code,
    string Message);
