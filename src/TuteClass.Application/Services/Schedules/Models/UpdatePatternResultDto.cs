namespace TuteClass.Application.Services.Schedules.Models;

public sealed record UpdatePatternResultDto(
    Guid PatternId,
    Guid? ClosedPatternId,
    int KeptCount,
    int UpdatedCount,
    int CreatedCount,
    int CancelledCount,
    string Message);
