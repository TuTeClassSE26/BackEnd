using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.API.Contracts.Users;
using TuteClass.Application.Services.Users;
using TuteClass.Application.Services.Users.Models;

namespace TuteClass.API.Controllers;

/// <summary>
/// Authenticated profile and session management APIs.
/// </summary>
[Authorize]
[ApiController]
[Route("api/users")]
public sealed class UsersController(IUserProfileService userProfileService) : ControllerBase
{
    [HttpGet("me")]
    [ProducesResponseType(typeof(UserProfileDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<UserProfileDto>> GetMyProfile(CancellationToken cancellationToken)
    {
        var profile = await userProfileService.GetMyProfileAsync(cancellationToken);
        return Ok(profile);
    }

    [HttpPut("me")]
    [ProducesResponseType(typeof(UserProfileDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<UserProfileDto>> UpdateMyProfile(
        [FromBody] UpdateMyProfileRequest request,
        CancellationToken cancellationToken)
    {
        var input = new UpdateMyProfileInput(
            request.FullName,
            request.Phone,
            request.DateOfBirth,
            request.SchoolName,
            request.ParentName,
            request.ParentPhone);

        var profile = await userProfileService.UpdateMyProfileAsync(input, cancellationToken);
        return Ok(profile);
    }

    [HttpPut("me/bank")]
    [ProducesResponseType(typeof(UserProfileDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<UserProfileDto>> UpdateTeacherBank(
        [FromBody] UpdateTeacherBankRequest request,
        CancellationToken cancellationToken)
    {
        var profile = await userProfileService.UpdateTeacherBankAsync(
            new UpdateTeacherBankInput(
                request.BankAccountNumber,
                request.BankName,
                request.BankAccountHolderName),
            cancellationToken);

        return Ok(profile);
    }

    [HttpPut("me/teaching-window")]
    [ProducesResponseType(typeof(UserProfileDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<UserProfileDto>> UpdateTeacherTeachingWindow(
        [FromBody] UpdateTeacherTeachingWindowRequest request,
        CancellationToken cancellationToken)
    {
        var profile = await userProfileService.UpdateTeacherTeachingWindowAsync(
            new UpdateTeacherTeachingWindowInput(request.Start, request.End),
            cancellationToken);

        return Ok(profile);
    }

    [HttpPost("me/avatar")]
    [ProducesResponseType(typeof(ChangeAvatarResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<ActionResult<ChangeAvatarResult>> ChangeAvatar(
        IFormFile file,
        CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(new { status = 400, title = "Avatar file is required." });
        }

        await using var stream = file.OpenReadStream();
        var result = await userProfileService.ChangeAvatarAsync(
            new ChangeAvatarInput(stream, file.FileName, file.ContentType),
            cancellationToken);

        return Ok(result);
    }

    [HttpPost("me/change-password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> ChangePassword(
        [FromBody] ChangePasswordRequest request,
        CancellationToken cancellationToken)
    {
        await userProfileService.ChangePasswordAsync(
            new ChangePasswordInput(
                request.CurrentPassword,
                request.NewPassword,
                request.CurrentRefreshToken),
            cancellationToken);

        return NoContent();
    }

    [HttpGet("me/sessions")]
    [ProducesResponseType(typeof(IReadOnlyList<UserSessionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<UserSessionDto>>> GetMySessions(
        [FromHeader(Name = "X-Refresh-Token")] string? currentRefreshToken,
        CancellationToken cancellationToken)
    {
        var sessions = await userProfileService.GetMySessionsAsync(currentRefreshToken, cancellationToken);
        return Ok(sessions);
    }

    [HttpDelete("me/sessions/{sessionId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RevokeSession(Guid sessionId, CancellationToken cancellationToken)
    {
        await userProfileService.RevokeSessionAsync(sessionId, cancellationToken);
        return NoContent();
    }

    [HttpPost("me/sessions/revoke-others")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> RevokeOtherSessions(
        [FromBody] RevokeOtherSessionsRequest request,
        CancellationToken cancellationToken)
    {
        await userProfileService.RevokeOtherSessionsAsync(request.CurrentRefreshToken, cancellationToken);
        return NoContent();
    }
}
