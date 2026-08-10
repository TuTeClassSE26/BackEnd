using MediatR;

namespace TuteClass.Application.Features.Auth.Commands.RequestEmailVerification;

public sealed record RequestEmailVerificationCommand(string Email) : IRequest;
