namespace TuteClass.Application.Services.ExamImports.Models;

public sealed record PublishedExamResultDto(
    Guid JobId,
    Guid ExamId,
    string ExamName,
    Guid ClassId,
    Guid SessionId,
    DateTime Deadline,
    int? DurationMinutes,
    int QuestionCount,
    decimal TotalScore,
    string Status,
    DateTime PublishedAt);
