using TuteClass.Application.Services.Users.Models;

namespace TuteClass.Application.Services.Users;

public interface IUserProfileService
{
    Task<UserProfileDto> GetMyProfileAsync(CancellationToken cancellationToken = default);

    Task<UserProfileDto> UpdateMyProfileAsync(
        UpdateMyProfileInput input,
        CancellationToken cancellationToken = default);

    Task<UserProfileDto> UpdateTeacherBankAsync(
        UpdateTeacherBankInput input,
        CancellationToken cancellationToken = default);

    Task<UserProfileDto> UpdateTeacherTeachingWindowAsync(
        UpdateTeacherTeachingWindowInput input,
        CancellationToken cancellationToken = default);

    Task<ChangeAvatarResult> ChangeAvatarAsync(
        ChangeAvatarInput input,
        CancellationToken cancellationToken = default);

    Task ChangePasswordAsync(
        ChangePasswordInput input,
        CancellationToken cancellationToken = default);

    /// <param name="currentRefreshToken">
    /// Optional raw refresh token of this device — used only to mark <c>IsCurrent</c>.
    /// </param>
    Task<IReadOnlyList<UserSessionDto>> GetMySessionsAsync(
        string? currentRefreshToken = null,
        CancellationToken cancellationToken = default);

    Task RevokeSessionAsync(
        Guid sessionId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Revokes every active refresh token except the one matching <paramref name="currentRefreshToken"/>.
    /// </summary>
    Task RevokeOtherSessionsAsync(
        string currentRefreshToken,
        CancellationToken cancellationToken = default);
}
