namespace TuteClass.Application.Services.ExamImports.Models.AiContracts;

public sealed record ExamImportAiCommand(
    string MessageId,
    string CorrelationId,
    Guid JobId,
    Guid? DocumentId,
    string ExamName,
    Guid SubjectId,
    string GradeId,
    Guid SessionId,
    ExamImportSourceDocument Source,
    string ContractVersion = "1.0",
    DateTime Timestamp = default);

public sealed record ExamImportSourceDocument(
    string Bucket,
    string Key,
    string ContentType,
    string OriginalFileName);
