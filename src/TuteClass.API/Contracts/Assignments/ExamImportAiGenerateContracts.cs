namespace TuteClass.API.Contracts.Assignments;

public sealed record ExamImportAiGenerateRequest(
    string ExamName,
    Guid SubjectId,
    string GradeId,
    Guid SessionId,
    Guid TextbookSeriesId,
    IReadOnlyList<ExamImportAiMatrixRowRequest> Matrix,
    decimal TotalScore);

public sealed record ExamImportAiMatrixRowRequest(
    Guid KnowledgeNodeId,
    int Recognize,
    int Understand,
    int Apply,
    int Mcq,
    int TrueFalse,
    int Essay,
    string? RequirementText = null,
    int ApplyHigh = 0);

public sealed record ExamImportAiGenerateResponse(
    Guid JobId,
    string ExamName,
    Guid SubjectId,
    string GradeId,
    Guid SessionId,
    string Status,
    int Progress,
    string Message);
