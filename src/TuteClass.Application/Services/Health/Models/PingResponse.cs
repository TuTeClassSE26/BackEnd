namespace TuteClass.Application.Services.Health.Models;

public sealed record PingResponse(string Message, DateTime TimestampUtc);
