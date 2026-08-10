using MediatR;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.Features.Auth.Commands.VerifyEmail;

public sealed class VerifyEmailCommandHandler(
    IUserTokenRepository userTokenRepository,
    IUnitOfWork unitOfWork,
    ITokenHasher tokenHasher,
    IDateTime dateTime,
    ILogger<VerifyEmailCommandHandler> logger) : IRequestHandler<VerifyEmailCommand>
{
    public async Task Handle(VerifyEmailCommand request, CancellationToken cancellationToken)
    {
        var utcNow = dateTime.UtcNow;
        var tokenHash = tokenHasher.Hash(request.Token);
        var token = await userTokenRepository.GetActiveByHashAsync(
            tokenHash,
            UserTokenTypes.EmailVerification,
            utcNow,
            cancellationToken) ?? throw new BadRequestException("Email verification token is invalid or expired.");

        token.User.EmailVerified = true;
        token.UsedAt = utcNow;

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Email verified for user {UserId}.", token.UserId);
    }
}
