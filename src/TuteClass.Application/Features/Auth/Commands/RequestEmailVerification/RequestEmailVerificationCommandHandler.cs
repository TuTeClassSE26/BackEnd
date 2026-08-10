using MediatR;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;

namespace TuteClass.Application.Features.Auth.Commands.RequestEmailVerification;

public sealed class RequestEmailVerificationCommandHandler(
    IUserRepository userRepository,
    IEmailVerificationService emailVerificationService,
    ILogger<RequestEmailVerificationCommandHandler> logger) : IRequestHandler<RequestEmailVerificationCommand>
{
    public async Task Handle(RequestEmailVerificationCommand request, CancellationToken cancellationToken)
    {
        var user = await userRepository.GetByEmailAsync(request.Email, cancellationToken);

        if (user is null || user.EmailVerified)
        {
            logger.LogInformation("Email verification requested for non-actionable email.");
            return;
        }

        await emailVerificationService.SendVerificationEmailAsync(user, cancellationToken);

        logger.LogInformation("Email verification token created for user {UserId}.", user.UserId);
    }
}
