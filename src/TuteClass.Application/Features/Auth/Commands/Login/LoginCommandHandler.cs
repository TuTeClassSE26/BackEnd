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
            throw new UnauthorizedException("Invalid email or password.");
        }

        if (!user.Status.Equals("Active", StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedException("Account is inactive or banned.");
        }

        if (!user.EmailVerified)
        {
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

        logger.LogInformation("User logged in successfully. UserId: {UserId}, Email: {Email}", user.UserId, user.Email);

        return new AuthResponseDto(
            accessToken.Token,
            rawRefreshToken,
            accessToken.ExpiresAt,
            refreshTokenExpiresAt,
            new AuthUserDto(user.UserId, user.FullName, user.Email, roleName));
    }
}
