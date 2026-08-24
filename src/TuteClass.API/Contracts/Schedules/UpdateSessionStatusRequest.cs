using TuteClass.Application.Services.Schedules.Models;

namespace TuteClass.API.Contracts.Schedules;

public sealed record UpdateSessionStatusRequest(
    string Status,
    string? CancellationReason)
{
    public UpdateSessionStatusInput ToInput()
        => new(Status, CancellationReason);
}
