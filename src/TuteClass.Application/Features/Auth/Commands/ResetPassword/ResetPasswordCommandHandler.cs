using MediatR;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.Features.Auth.Commands.ResetPassword;

public sealed class ResetPasswordCommandHandler(
    IUserTokenRepository userTokenRepository,
    IUserRepository userRepository,
    IUnitOfWork unitOfWork,
    ITokenHasher tokenHasher,
    IPasswordHasher passwordHasher,
    IDateTime dateTime,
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
            cancellationToken) ?? throw new BadRequestException("Password reset token is invalid or expired.");

        token.User.PasswordHash = passwordHasher.Hash(request.NewPassword);
        token.User.Provider = string.IsNullOrWhiteSpace(token.User.Provider) ? "Local" : token.User.Provider;
        token.UsedAt = utcNow;

        var activeRefreshTokens = await userRepository.GetActiveRefreshTokensAsync(
            token.UserId,
            utcNow,
            cancellationToken);

        foreach (var refreshToken in activeRefreshTokens)
        {
            refreshToken.RevokedAt = utcNow;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Password reset for user {UserId}; revoked {Count} refresh token(s).",
            token.UserId,
            activeRefreshTokens.Count);
    }
}
