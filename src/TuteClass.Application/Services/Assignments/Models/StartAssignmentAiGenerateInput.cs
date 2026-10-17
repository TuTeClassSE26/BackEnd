namespace TuteClass.Application.Services.Assignments.Models;

public sealed record StartAssignmentAiGenerateInput(
    string ExamName,
    Guid SubjectId,
    string GradeId,
    Guid SessionId,
    Guid TextbookSeriesId,
    IReadOnlyList<Guid> KnowledgeNodeIds,
    int McqCount,
    int EssayCount,
    decimal TotalScore,
    AssignmentAiDifficultyDistribution DifficultyDistribution,
    int TrueFalseCount = 0);

public sealed record AssignmentAiDifficultyDistribution(
    double Easy,
    double Medium,
    double Hard);

public sealed record StartAssignmentAiGenerateResultDto(
    Guid JobId,
    string ExamName,
    Guid SubjectId,
    string GradeId,
    Guid SessionId,
    string Status,
    int Progress,
    string Message);
