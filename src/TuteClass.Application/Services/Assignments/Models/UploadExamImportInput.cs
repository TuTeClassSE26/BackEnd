namespace TuteClass.Application.Services.Assignments.Models;

public sealed record UploadExamImportInput(
    Stream Content,
    string FileName,
    string ContentType,
    long Length,
    string ExamName,
    Guid SubjectId,
    string GradeId,
    Guid SessionId,
    Guid TextbookSeriesId = default);
