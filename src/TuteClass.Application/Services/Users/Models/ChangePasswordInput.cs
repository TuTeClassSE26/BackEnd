namespace TuteClass.Application.Services.Users.Models;

public sealed record ChangePasswordInput(
    string CurrentPassword,
    string NewPassword,
    string CurrentRefreshToken);
