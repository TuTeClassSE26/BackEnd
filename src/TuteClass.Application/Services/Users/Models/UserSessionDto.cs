namespace TuteClass.Application.Services.Users.Models;

public sealed record UserSessionDto(
    Guid SessionId,
    DateTime CreatedAt,
    DateTime ExpiresAt,
    string? CreatedByIp,
    bool IsCurrent);
