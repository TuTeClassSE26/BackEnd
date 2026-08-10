using MediatR;
using TuteClass.Application.Features.Auth.DTOs;

namespace TuteClass.Application.Features.Auth.Commands.GoogleLogin;

public sealed record GoogleLoginCommand(string IdToken) : IRequest<AuthResponseDto>;
