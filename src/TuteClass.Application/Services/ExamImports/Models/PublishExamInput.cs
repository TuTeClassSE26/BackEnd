namespace TuteClass.Application.Services.ExamImports.Models;

/// <summary>
/// Teacher-selected publication settings for a verified exam import job.
/// </summary>
public sealed record PublishExamInput(
    Guid SessionId,
    DateTime Deadline,
    int? DurationMinutes);
