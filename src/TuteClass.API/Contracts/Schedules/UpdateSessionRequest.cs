namespace TuteClass.API.Contracts.Schedules;

public sealed record UpdateSessionRequest(
    DateTime StartDateTime,
    DateTime EndDateTime,
    string? Location,
    string? MeetingLink);
