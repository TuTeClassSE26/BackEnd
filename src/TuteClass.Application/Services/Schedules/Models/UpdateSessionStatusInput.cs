namespace TuteClass.Application.Services.Schedules.Models;

public sealed record UpdateSessionStatusInput(
    string Status,
    string? CancellationReason);
