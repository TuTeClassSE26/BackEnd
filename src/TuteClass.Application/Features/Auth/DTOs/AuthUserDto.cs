namespace TuteClass.Application.Features.Auth.DTOs;

public sealed record AuthUserDto(
    Guid UserId,
    string FullName,
    string Email,
    string RoleName);
