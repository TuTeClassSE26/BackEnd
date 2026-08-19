namespace TuteClass.Application.Services.Schedules.Models;

public sealed record UpdateSessionInput(
    DateTime StartDateTime,
    DateTime EndDateTime,
    string? Location,
    string? MeetingLink);
