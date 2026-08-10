using MediatR;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Application.Common.Models;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.Features.Auth.Commands.ForgotPassword;

public sealed class ForgotPasswordCommandHandler(
    IUserRepository userRepository,
    IUserTokenRepository userTokenRepository,
    IUnitOfWork unitOfWork,
    ISecureTokenGenerator tokenGenerator,
    ITokenHasher tokenHasher,
    IDateTime dateTime,
    IEmailSender emailSender,
    IAuthLinkBuilder authLinkBuilder,
    ILogger<ForgotPasswordCommandHandler> logger) : IRequestHandler<ForgotPasswordCommand>
{
    public async Task Handle(ForgotPasswordCommand request, CancellationToken cancellationToken)
    {
        var user = await userRepository.GetByEmailAsync(request.Email, cancellationToken);

        var isGoogleOnlyAccount = user is not null &&
            user.Provider.Equals("Google", StringComparison.OrdinalIgnoreCase) &&
            string.IsNullOrEmpty(user.PasswordHash);

        if (user is null || isGoogleOnlyAccount)
        {
            logger.LogInformation("Password reset requested for a non-actionable account.");
            return;
        }

        var utcNow = dateTime.UtcNow;
        await userTokenRepository.RevokeActiveTokensAsync(
            user.UserId,
            UserTokenTypes.PasswordReset,
            utcNow,
            cancellationToken);

        var rawToken = tokenGenerator.GenerateToken();
        var token = UserToken.Create(
            user.UserId,
            UserTokenTypes.PasswordReset,
            tokenHasher.Hash(rawToken),
            utcNow.AddMinutes(30));

        await userTokenRepository.AddAsync(token, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var link = authLinkBuilder.BuildPasswordResetLink(rawToken);
        await emailSender.SendAsync(
            new EmailMessage(
                [new EmailRecipient(user.Email, user.FullName)],
                "Reset your TuteClass password",
                $"<p>Hi {user.FullName},</p><p>Reset your password by opening this link:</p><p><a href=\"{link}\">Reset password</a></p>",
                $"Reset your password: {link}"),
            cancellationToken);

        logger.LogInformation("Password reset token created for user {UserId}.", user.UserId);
    }
}
