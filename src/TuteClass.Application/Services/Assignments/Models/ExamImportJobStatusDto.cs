namespace TuteClass.Application.Services.Assignments.Models;

public sealed record ExamImportJobStatusDto(
    Guid JobId,
    string Status,
    int Progress,
    string? CurrentStage,
    bool PreviewAvailable,
    DateTime? CompletedAt,
    ExamImportJobErrorDto? Error);

public sealed record ExamImportJobErrorDto(
    string Code,
    string Message);
