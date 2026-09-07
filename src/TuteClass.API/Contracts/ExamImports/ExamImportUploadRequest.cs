namespace TuteClass.API.Contracts.ExamImports;

public sealed record ExamImportUploadRequest(
    IFormFile? File,
    string ExamName,
    Guid SubjectId,
    string GradeId,
    Guid SessionId);
