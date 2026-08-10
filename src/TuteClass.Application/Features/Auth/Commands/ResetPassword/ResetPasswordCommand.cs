using MediatR;

namespace TuteClass.Application.Features.Auth.Commands.ResetPassword;

public sealed record ResetPasswordCommand(
    string ResetToken,
    string NewPassword) : IRequest;
