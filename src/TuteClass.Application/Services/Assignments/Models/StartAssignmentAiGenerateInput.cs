namespace TuteClass.Application.Services.Assignments.Models;

public sealed record StartAssignmentAiGenerateInput(
    string ExamName,
    Guid SubjectId,
    string GradeId,
    Guid SessionId,
    IReadOnlyList<string> Topics,
    int McqCount,
    int EssayCount,
    decimal TotalScore,
    AssignmentAiDifficultyDistribution DifficultyDistribution,
    string? Chapter = null,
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
