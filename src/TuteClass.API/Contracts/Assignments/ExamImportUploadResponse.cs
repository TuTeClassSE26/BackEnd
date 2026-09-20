namespace TuteClass.API.Contracts.Assignments;

public sealed record ExamImportUploadResponse(
    Guid JobId,
    string ExamName,
    Guid SubjectId,
    string GradeId,
    Guid SessionId,
    string FileName,
    long FileSizeBytes,
    string ContentType,
    string Status,
    int Progress,
    string? OriginalBucket,
    string? OriginalKey,
    string Message);
