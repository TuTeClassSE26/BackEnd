using MediatR;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;

namespace TuteClass.Application.Features.Auth.Commands.Logout;

public sealed class LogoutCommandHandler(
    IUserRepository userRepository,
    IUnitOfWork unitOfWork,
    ITokenService tokenService,
    IDateTime dateTime,
    ICurrentUser currentUser,
    ILogger<LogoutCommandHandler> logger) : IRequestHandler<LogoutCommand>
{
    public async Task Handle(LogoutCommand request, CancellationToken cancellationToken)
    {
        var tokenHash = tokenService.HashRefreshToken(request.RefreshToken);

        var tokenEntity = await userRepository.GetRefreshTokenByHashAsync(tokenHash, cancellationToken);
        if (tokenEntity is not null && tokenEntity.RevokedAt is null)
        {
            tokenEntity.RevokedAt = dateTime.UtcNow;
            tokenEntity.RevokedByIp = currentUser.IpAddress;

            await unitOfWork.SaveChangesAsync(cancellationToken);

            logger.LogInformation("User logout completed for {UserId}", tokenEntity.UserId);
            return;
        }

        logger.LogDebug("Logout request completed for an inactive or unknown session");
    }
}
