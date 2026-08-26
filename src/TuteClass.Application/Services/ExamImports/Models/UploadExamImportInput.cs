namespace TuteClass.Application.Services.ExamImports.Models;

public sealed record UploadExamImportInput(
    Stream Content,
    string FileName,
    string ContentType,
    long Length,
    string ExamName,
    Guid SubjectId,
    string GradeId,
    Guid SessionId);
