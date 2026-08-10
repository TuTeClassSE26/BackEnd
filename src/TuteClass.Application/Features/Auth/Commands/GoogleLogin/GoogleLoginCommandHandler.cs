using MediatR;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Application.Features.Auth.DTOs;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.Features.Auth.Commands.GoogleLogin;

public sealed class GoogleLoginCommandHandler(
    IUserRepository userRepository,
    IUnitOfWork unitOfWork,
    IGoogleOAuthService googleOAuthService,
    IDateTime dateTime,
    ILogger<GoogleLoginCommandHandler> logger) : IRequestHandler<GoogleLoginCommand, AuthResultDto>
{
    public async Task<AuthResultDto> Handle(GoogleLoginCommand request, CancellationToken cancellationToken)
    {
        var googleUser = await googleOAuthService.VerifyIdTokenAsync(request.IdToken, cancellationToken);

        var user = await userRepository.GetByGoogleIdAsync(googleUser.GoogleId, cancellationToken)
                   ?? await userRepository.GetByEmailAsync(googleUser.Email, cancellationToken);

        if (user is null)
        {
            user = new User
            {
                RoleId = 3,
                FullName = string.IsNullOrWhiteSpace(googleUser.FullName) ? googleUser.Email : googleUser.FullName,
                Email = googleUser.Email,
                GoogleId = googleUser.GoogleId,
                Provider = "Google",
                EmailVerified = googleUser.EmailVerified,
                AvatarUrl = googleUser.AvatarUrl,
                Status = "Active",
                LastLoginAt = dateTime.UtcNow
            };

            await userRepository.AddAsync(user, cancellationToken);
            logger.LogInformation("Created Google user for email {Email}.", googleUser.Email);
        }
        else
        {
            if (string.IsNullOrWhiteSpace(user.GoogleId))
            {
                user.GoogleId = googleUser.GoogleId;
            }

            user.EmailVerified = user.EmailVerified || googleUser.EmailVerified;
            user.AvatarUrl ??= googleUser.AvatarUrl;
            user.LastLoginAt = dateTime.UtcNow;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new AuthResultDto(
            user.UserId,
            user.Email,
            user.FullName,
            user.EmailVerified,
            user.Provider,
            user.AvatarUrl);
    }
}
