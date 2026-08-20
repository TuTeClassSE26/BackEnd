namespace TuteClass.Application.Services.Schedules.Models;

public sealed record ConvertToRecurringResultDto(
    Guid PatternId,
    Guid SourceSessionId,
    int GeneratedSessionsCount,
    string Message);
