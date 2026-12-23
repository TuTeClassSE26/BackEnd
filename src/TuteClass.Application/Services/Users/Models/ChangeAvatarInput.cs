namespace TuteClass.Application.Services.Users.Models;

public sealed record ChangeAvatarInput(
    Stream Content,
    string FileName,
    string ContentType);

public sealed record ChangeAvatarResult(string AvatarUrl);
