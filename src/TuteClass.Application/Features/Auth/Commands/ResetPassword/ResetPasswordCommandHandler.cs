using MediatR;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.Features.Auth.Commands.ResetPassword;

public sealed class ResetPasswordCommandHandler(
    IPasswordResetTokenService passwordResetTokenService,
    IUserRepository userRepository,
    IUnitOfWork unitOfWork,
    IPasswordHasher passwordHasher,
    IDateTime dateTime,
    ILogger<ResetPasswordCommandHandler> logger) : IRequestHandler<ResetPasswordCommand>
{
    public async Task Handle(ResetPasswordCommand request, CancellationToken cancellationToken)
    {
        var email = await passwordResetTokenService.ValidateTokenAndGetEmailAsync(request.ResetToken, cancellationToken);
        if (string.IsNullOrWhiteSpace(email))
        {
            throw new BadRequestException("Invalid or expired reset token.");
        }

        var normalizedEmail = email.Trim().ToLowerInvariant();
        var user = await userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);
        if (user is null)
        {
            throw new BadRequestException("Invalid or expired reset token.");
        }

        user.PasswordHash = passwordHasher.Hash(request.NewPassword);

        var utcNow = dateTime.UtcNow;
        var activeTokens = await userRepository.GetActiveRefreshTokensAsync(user.UserId, utcNow, cancellationToken);
        foreach (var token in activeTokens)
        {
            token.RevokedAt = utcNow;
        }

        await passwordResetTokenService.InvalidateTokenAsync(request.ResetToken, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Password reset successfully for user {UserId}; revoked {Count} active refresh token(s).",
            user.UserId,
            activeTokens.Count);
    }
}
