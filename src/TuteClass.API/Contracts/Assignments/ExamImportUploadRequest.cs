namespace TuteClass.API.Contracts.Assignments;

public sealed record ExamImportUploadRequest(
    IFormFile? File,
    string ExamName,
    Guid SubjectId,
    string GradeId,
    Guid SessionId,
    Guid TextbookSeriesId = default);
