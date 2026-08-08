using MediatR;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Application.Features.Users.Queries.GetMyProfile;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.Features.Users.Commands.ChangePassword;

public sealed class ChangePasswordCommandHandler(
    IUserRepository userRepository,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IPasswordHasher passwordHasher,
    IDateTime dateTime,
    ILogger<ChangePasswordCommandHandler> logger) : IRequestHandler<ChangePasswordCommand>
{
    public async Task Handle(ChangePasswordCommand request, CancellationToken cancellationToken)
    {
        var userId = GetMyProfileQueryHandler.RequireUserId(currentUser);

        var user = await userRepository.GetByIdAsync(userId, cancellationToken)
            ?? throw new NotFoundException(nameof(User), userId);

        if (string.IsNullOrWhiteSpace(user.PasswordHash))
        {
            throw new BadRequestException(
                "This account has no local password (e.g. Google sign-in). Set a password first or use another sign-in method.");
        }

        if (!passwordHasher.Verify(request.CurrentPassword, user.PasswordHash))
        {
            throw new BadRequestException("Current password is incorrect.");
        }

        user.PasswordHash = passwordHasher.Hash(request.NewPassword);

        var utcNow = dateTime.UtcNow;
        var activeTokens = await userRepository.GetActiveRefreshTokensAsync(userId, utcNow, cancellationToken);

        foreach (var token in activeTokens)
        {
            token.RevokedAt = utcNow;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Password changed for user {UserId}; revoked {Count} refresh token(s).",
            userId,
            activeTokens.Count);
    }
}
