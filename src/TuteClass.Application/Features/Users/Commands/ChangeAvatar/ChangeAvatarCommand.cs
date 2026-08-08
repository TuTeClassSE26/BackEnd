using MediatR;

namespace TuteClass.Application.Features.Users.Commands.ChangeAvatar;

public sealed record ChangeAvatarCommand(
    Stream Content,
    string FileName,
    string ContentType) : IRequest<ChangeAvatarResult>;

public sealed record ChangeAvatarResult(string AvatarUrl);
