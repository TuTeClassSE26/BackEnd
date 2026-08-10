namespace TuteClass.Application.Features.Auth.DTOs;

public sealed record RegisterResponseDto(
    Guid UserId,
    string FullName,
    string Email,
    string RoleName,
    DateTime CreatedAt);
