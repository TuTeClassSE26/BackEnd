namespace TuteClass.Application.Services.ExamImports.Models;

public sealed record ExamImportUploadResultDto(
    Guid JobId,
    string ExamName,
    Guid SubjectId,
    string GradeId,
    Guid SessionId,
    string FileName,
    long FileSizeBytes,
    string ContentType,
    string Status = "QUEUED",
    int Progress = 0,
    string? OriginalBucket = null,
    string? OriginalKey = null,
    string Message = "Exam import file uploaded and validated successfully.");
