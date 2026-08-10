namespace TuteClass.Application.Features.Auth.DTOs;

public sealed record AuthResultDto(
    Guid UserId,
    string Email,
    string FullName,
    bool EmailVerified,
    string Provider,
    string? AvatarUrl);
