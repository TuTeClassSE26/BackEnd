namespace TuteClass.API.Contracts.Admin;

public sealed record UpdateClassStatusRequest(string Status, string? Reason = null);
