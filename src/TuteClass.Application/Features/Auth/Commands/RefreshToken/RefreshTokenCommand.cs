using MediatR;
using TuteClass.Application.Features.Auth.DTOs;

namespace TuteClass.Application.Features.Auth.Commands.RefreshToken;

public sealed record RefreshTokenCommand(
    string RefreshToken) : IRequest<AuthResponseDto>;
