namespace TuteClass.Application.Common.Models;

public sealed record GoogleUserInfo(
    string GoogleId,
    string Email,
    bool EmailVerified,
    string? FullName,
    string? AvatarUrl);
