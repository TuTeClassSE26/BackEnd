using MediatR;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Application.Features.Auth.DTOs;
using TuteClass.Domain.Entities.Users;
using RefreshTokenEntity = TuteClass.Domain.Entities.Users.RefreshToken;

namespace TuteClass.Application.Features.Auth.Commands.GoogleLogin;

public sealed class GoogleLoginCommandHandler(
    IUserRepository userRepository,
    IUnitOfWork unitOfWork,
    IGoogleOAuthService googleOAuthService,
    ITokenService tokenService,
    IDateTime dateTime,
    ICurrentUser currentUser,
    ILogger<GoogleLoginCommandHandler> logger) : IRequestHandler<GoogleLoginCommand, AuthResponseDto>
{
    public async Task<AuthResponseDto> Handle(GoogleLoginCommand request, CancellationToken cancellationToken)
    {
        var googleUser = await googleOAuthService.VerifyIdTokenAsync(request.IdToken, cancellationToken);
        if (!googleUser.EmailVerified)
        {
            throw new UnauthorizedException("Google account email must be verified before login.");
        }

        var normalizedEmail = googleUser.Email.Trim().ToLowerInvariant();

        var user = await userRepository.GetByGoogleIdAsync(googleUser.GoogleId, cancellationToken)
                   ?? await userRepository.GetByEmailAsync(normalizedEmail, cancellationToken);

        var utcNow = dateTime.UtcNow;
        Role role;

        if (user is null)
        {
            role = await userRepository.GetRoleByNameAsync("Student", cancellationToken)
                ?? throw new BadRequestException("Student role was not found.");

            user = new User
            {
                RoleId = role.RoleId,
                FullName = string.IsNullOrWhiteSpace(googleUser.FullName) ? normalizedEmail : googleUser.FullName,
                Email = normalizedEmail,
                GoogleId = googleUser.GoogleId,
                Provider = "Google",
                EmailVerified = true,
                AvatarUrl = googleUser.AvatarUrl,
                Status = "Active",
                LastLoginAt = utcNow,
                Role = role
            };
            user.StudentProfile = new StudentProfile { UserId = user.UserId };

            await userRepository.AddAsync(user, cancellationToken);
            logger.LogInformation("Created Google user {UserId}.", user.UserId);
        }
        else
        {
            if (!user.Status.Equals("Active", StringComparison.OrdinalIgnoreCase))
            {
                throw new UnauthorizedException("Account is inactive or banned.");
            }

            role = await userRepository.GetRoleByIdAsync(user.RoleId, cancellationToken)
                ?? throw new BadRequestException("User role was not found.");

            if (string.IsNullOrWhiteSpace(user.GoogleId))
            {
                user.GoogleId = googleUser.GoogleId;
            }

            user.Provider = string.IsNullOrWhiteSpace(user.Provider) ? "Google" : user.Provider;
            user.EmailVerified = true;
            user.AvatarUrl ??= googleUser.AvatarUrl;
            user.LastLoginAt = utcNow;
            user.Role = role;
        }

        var accessToken = tokenService.GenerateAccessToken(user, role.RoleName);
        var rawRefreshToken = tokenService.GenerateRefreshToken();
        var refreshTokenHash = tokenService.HashRefreshToken(rawRefreshToken);
        var refreshTokenExpiresAt = utcNow.AddDays(tokenService.RefreshTokenExpirationDays);

        await userRepository.AddRefreshTokenAsync(
            new RefreshTokenEntity
            {
                RefreshTokenId = Guid.NewGuid(),
                UserId = user.UserId,
                TokenHash = refreshTokenHash,
                ExpiresAt = refreshTokenExpiresAt,
                CreatedByIp = currentUser.IpAddress
            },
            cancellationToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new AuthResponseDto(
            accessToken.Token,
            rawRefreshToken,
            accessToken.ExpiresAt,
            refreshTokenExpiresAt,
            new AuthUserDto(user.UserId, user.FullName, user.Email, role.RoleName));
    }
}
