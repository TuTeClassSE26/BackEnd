using MediatR;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.Features.Auth.Commands.ResetPassword;

public sealed class ResetPasswordCommandHandler(
    IUserTokenRepository userTokenRepository,
    ITokenHasher tokenHasher,
    IPasswordHasher passwordHasher,
    IDateTime dateTime,
    ICurrentUser currentUser,
    ILogger<ResetPasswordCommandHandler> logger) : IRequestHandler<ResetPasswordCommand>
{
    public async Task Handle(ResetPasswordCommand request, CancellationToken cancellationToken)
    {
        var utcNow = dateTime.UtcNow;
        var tokenHash = tokenHasher.Hash(request.Token);
        var token = await userTokenRepository.GetActiveByHashAsync(
            tokenHash,
            UserTokenTypes.PasswordReset,
            utcNow,
            cancellationToken);

        if (token is null)
        {
            logger.LogWarning(
                "Password reset request rejected because the recovery token is invalid or unavailable");
            throw new BadRequestException("Password reset token is invalid or expired.");
        }

        var isGoogleOnlyAccount =
            token.User.Provider.Equals("Google", StringComparison.OrdinalIgnoreCase) &&
            string.IsNullOrEmpty(token.User.PasswordHash);

        if (isGoogleOnlyAccount)
        {
            logger.LogWarning(
                "Password reset rejected for {UserId} because local credentials are unavailable",
                token.UserId);
            throw new BadRequestException("Password reset token is invalid or expired.");
        }

        var newPasswordHash = passwordHasher.Hash(request.NewPassword);
        var resetSucceeded = await userTokenRepository.TryResetPasswordAsync(
            token.UserTokenId,
            tokenHash,
            newPasswordHash,
            utcNow,
            currentUser.IpAddress,
            cancellationToken);

        if (!resetSucceeded)
        {
            logger.LogWarning(
                "Password reset request rejected because the recovery token was already consumed");
            throw new BadRequestException("Password reset token is invalid or expired.");
        }

        logger.LogInformation("Password reset completed for {UserId}", token.UserId);
    }
}
