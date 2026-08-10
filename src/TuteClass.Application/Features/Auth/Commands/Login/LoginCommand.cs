using MediatR;
using TuteClass.Application.Features.Auth.DTOs;

namespace TuteClass.Application.Features.Auth.Commands.Login;

public sealed record LoginCommand(
    string Email,
    string Password) : IRequest<AuthResponseDto>;
