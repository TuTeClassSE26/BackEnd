using MediatR;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Application.Features.Auth.DTOs;
using RefreshTokenEntity = TuteClass.Domain.Entities.Users.RefreshToken;

namespace TuteClass.Application.Features.Auth.Commands.Login;

public sealed class LoginCommandHandler(
    IUserRepository userRepository,
    IUnitOfWork unitOfWork,
    IPasswordHasher passwordHasher,
    ITokenService tokenService,
    IDateTime dateTime,
    ICurrentUser currentUser,
    ILogger<LoginCommandHandler> logger) : IRequestHandler<LoginCommand, AuthResponseDto>
{
    public async Task<AuthResponseDto> Handle(LoginCommand request, CancellationToken cancellationToken)
    {
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();

        var user = await userRepository.GetByEmailWithRoleAsync(normalizedEmail, cancellationToken);
        if (user is null || string.IsNullOrEmpty(user.PasswordHash) || !passwordHasher.Verify(request.Password, user.PasswordHash))
        {
            logger.LogWarning("Login attempt rejected due to invalid credentials");
            throw new UnauthorizedException("Invalid email or password.");
        }

        if (!user.Status.Equals("Active", StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning(
                "Login rejected for {UserId} because account status is {Status}",
                user.UserId,
                user.Status);
            throw new UnauthorizedException("Account is inactive or banned.");
        }

        if (!user.EmailVerified)
        {
            logger.LogWarning("Login rejected for {UserId} because email is not verified", user.UserId);
            throw new UnauthorizedException("Email verification is required before login.");
        }

        var roleName = user.Role?.RoleName ?? "Student";
        var utcNow = dateTime.UtcNow;

        user.LastLoginAt = utcNow;

        var accessToken = tokenService.GenerateAccessToken(user, roleName);
        var rawRefreshToken = tokenService.GenerateRefreshToken();
        var refreshTokenHash = tokenService.HashRefreshToken(rawRefreshToken);

        var refreshTokenExpiresAt = utcNow.AddDays(tokenService.RefreshTokenExpirationDays);

        var refreshTokenEntity = new RefreshTokenEntity
        {
            RefreshTokenId = Guid.NewGuid(),
            UserId = user.UserId,
            TokenHash = refreshTokenHash,
            ExpiresAt = refreshTokenExpiresAt,
            CreatedByIp = currentUser.IpAddress
        };

        await userRepository.AddRefreshTokenAsync(refreshTokenEntity, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "User login completed for {UserId} with role {Role}",
            user.UserId,
            roleName);

        return new AuthResponseDto(
            accessToken.Token,
            rawRefreshToken,
            accessToken.ExpiresAt,
            refreshTokenExpiresAt,
            new AuthUserDto(user.UserId, user.FullName, user.Email, roleName));
    }
}
