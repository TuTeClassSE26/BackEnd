using MediatR;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Application.Features.Auth.DTOs;
using RefreshTokenEntity = TuteClass.Domain.Entities.Users.RefreshToken;

namespace TuteClass.Application.Features.Auth.Commands.RefreshToken;

public sealed class RefreshTokenCommandHandler(
    IUserRepository userRepository,
    ITokenService tokenService,
    IDateTime dateTime,
    ICurrentUser currentUser,
    ILogger<RefreshTokenCommandHandler> logger) : IRequestHandler<RefreshTokenCommand, AuthResponseDto>
{
    public async Task<AuthResponseDto> Handle(RefreshTokenCommand request, CancellationToken cancellationToken)
    {
        var incomingHash = tokenService.HashRefreshToken(request.RefreshToken);

        var tokenEntity = await userRepository.GetRefreshTokenByHashAsync(incomingHash, cancellationToken);
        if (tokenEntity is null)
        {
            throw new UnauthorizedException("Invalid refresh token.");
        }

        if (tokenEntity.RevokedAt is not null)
        {
            throw new UnauthorizedException("Refresh token has been revoked.");
        }

        var utcNow = dateTime.UtcNow;
        if (tokenEntity.ExpiresAt <= utcNow)
        {
            throw new UnauthorizedException("Refresh token has expired.");
        }

        var user = tokenEntity.User;
        if (user is null || user.IsDeleted || !user.Status.Equals("Active", StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedException("User account is inactive or disabled.");
        }

        var roleName = user.Role?.RoleName ?? "Student";

        var newAccessToken = tokenService.GenerateAccessToken(user, roleName);
        var newRawRefreshToken = tokenService.GenerateRefreshToken();
        var newRefreshTokenHash = tokenService.HashRefreshToken(newRawRefreshToken);

        var refreshTokenExpiresAt = utcNow.AddDays(tokenService.RefreshTokenExpirationDays);

        var newTokenEntity = new RefreshTokenEntity
        {
            RefreshTokenId = Guid.NewGuid(),
            UserId = user.UserId,
            TokenHash = newRefreshTokenHash,
            ExpiresAt = refreshTokenExpiresAt,
            CreatedByIp = currentUser.IpAddress
        };

        var rotationSucceeded = await userRepository.TryRotateRefreshTokenAsync(
            tokenEntity.RefreshTokenId,
            utcNow,
            currentUser.IpAddress,
            newRefreshTokenHash,
            newTokenEntity,
            cancellationToken);

        if (!rotationSucceeded)
        {
            throw new UnauthorizedException("Refresh token has already been rotated or is no longer active.");
        }

        logger.LogInformation("Refresh token rotated successfully for user {UserId}", user.UserId);

        return new AuthResponseDto(
            newAccessToken.Token,
            newRawRefreshToken,
            newAccessToken.ExpiresAt,
            refreshTokenExpiresAt,
            new AuthUserDto(user.UserId, user.FullName, user.Email, roleName));
    }
}
