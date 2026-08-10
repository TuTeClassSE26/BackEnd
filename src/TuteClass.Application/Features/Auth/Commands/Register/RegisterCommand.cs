using MediatR;
using TuteClass.Application.Features.Auth.DTOs;

namespace TuteClass.Application.Features.Auth.Commands.Register;

public sealed record RegisterCommand(
    string FullName,
    string Email,
    string Password,
    string? Role) : IRequest<RegisterResponseDto>;
