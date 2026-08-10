using MediatR;

namespace TuteClass.Application.Features.Auth.Commands.Logout;

public sealed record LogoutCommand(
    string RefreshToken) : IRequest;
