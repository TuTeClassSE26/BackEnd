namespace TuteClass.API.Contracts.Assignments;

public sealed record ExamImportAiGenerateRequest(
    string ExamName,
    Guid SubjectId,
    string GradeId,
    Guid SessionId,
    Guid TextbookSeriesId,
    IReadOnlyList<Guid> KnowledgeNodeIds,
    int McqCount,
    int EssayCount,
    decimal TotalScore,
    ExamImportAiDifficultyDistributionRequest DifficultyDistribution,
    int TrueFalseCount = 0);

public sealed record ExamImportAiDifficultyDistributionRequest(
    double Easy,
    double Medium,
    double Hard);

public sealed record ExamImportAiGenerateResponse(
    Guid JobId,
    string ExamName,
    Guid SubjectId,
    string GradeId,
    Guid SessionId,
    string Status,
    int Progress,
    string Message);
