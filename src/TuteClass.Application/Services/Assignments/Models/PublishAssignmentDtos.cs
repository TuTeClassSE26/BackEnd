namespace TuteClass.Application.Services.Assignments.Models;

/// <summary>
/// Teacher-selected publication settings for a verified exam import job.
/// </summary>
public sealed record PublishExamInput(
    Guid SessionId,
    DateTime Deadline,
    int? DurationMinutes,
    string? ExamName = null, Guid? ExpectedReviewVersion = null,
    IReadOnlyList<VisualPublishBinding>? ExpectedQuestions = null);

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
