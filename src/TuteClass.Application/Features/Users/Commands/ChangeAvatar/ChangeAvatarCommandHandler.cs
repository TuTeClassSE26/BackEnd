using MediatR;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.IRepository;
using TuteClass.Application.Features.Users.Queries.GetMyProfile;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.Features.Users.Commands.ChangeAvatar;

public sealed class ChangeAvatarCommandHandler(
    IUserRepository userRepository,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IFileStorage fileStorage,
    ILogger<ChangeAvatarCommandHandler> logger) : IRequestHandler<ChangeAvatarCommand, ChangeAvatarResult>
{
    private const long MaxFileBytes = 5 * 1024 * 1024;

    public async Task<ChangeAvatarResult> Handle(ChangeAvatarCommand request, CancellationToken cancellationToken)
    {
        var userId = GetMyProfileQueryHandler.RequireUserId(currentUser);

        if (request.Content.CanSeek && request.Content.Length > MaxFileBytes)
        {
            throw new BadRequestException("Avatar file must be 5 MB or smaller.");
        }

        var user = await userRepository.GetByIdAsync(userId, cancellationToken)
            ?? throw new NotFoundException(nameof(User), userId);

        var previousAvatar = user.AvatarUrl;

        var avatarUrl = await fileStorage.UploadAsync(
            request.Content,
            request.FileName,
            request.ContentType,
            cancellationToken);

        user.AvatarUrl = avatarUrl;
        await unitOfWork.SaveChangesAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(previousAvatar))
        {
            try
            {
                await fileStorage.DeleteAsync(previousAvatar, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to delete previous avatar {AvatarUrl} for user {UserId}", previousAvatar, userId);
            }
        }

        return new ChangeAvatarResult(avatarUrl);
    }
}
