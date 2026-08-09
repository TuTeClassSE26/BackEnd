using MediatR;
using Microsoft.AspNetCore.Mvc;
using TuteClass.Application.Features.Users.Commands.ChangeAvatar;
using TuteClass.Application.Features.Users.Commands.ChangePassword;
using TuteClass.Application.Features.Users.Commands.UpdateMyProfile;
using TuteClass.Application.Features.Users.DTOs;
using TuteClass.Application.Features.Users.Queries.GetMyProfile;

namespace TuteClass.API.Controllers;

/// <summary>
/// Profile APIs. Authentication is enforced in handlers via <c>ICurrentUser</c>.
/// Add <c>[Authorize]</c> on this controller when Huy merges JWT Bearer.
/// Sessions API is deferred to a later build.
/// </summary>
[ApiController]
[Route("api/users")]
public sealed class UsersController(ISender sender) : ControllerBase
{
    [HttpGet("me")]
    [ProducesResponseType(typeof(UserProfileDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<UserProfileDto>> GetMyProfile(CancellationToken cancellationToken)
    {
        var profile = await sender.Send(new GetMyProfileQuery(), cancellationToken);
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
        var command = new UpdateMyProfileCommand(
            request.FullName,
            request.Phone,
            request.BankAccountNumber,
            request.BankName,
            request.BankAccountHolderName,
            request.DateOfBirth,
            request.SchoolName,
            request.ParentName,
            request.ParentPhone);

        var profile = await sender.Send(command, cancellationToken);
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
        var result = await sender.Send(
            new ChangeAvatarCommand(stream, file.FileName, file.ContentType),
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
        await sender.Send(
            new ChangePasswordCommand(request.CurrentPassword, request.NewPassword),
            cancellationToken);

        return NoContent();
    }
}

public sealed record UpdateMyProfileRequest(
    string FullName,
    string? Phone,
    string? BankAccountNumber,
    string? BankName,
    string? BankAccountHolderName,
    DateTime? DateOfBirth,
    string? SchoolName,
    string? ParentName,
    string? ParentPhone);

public sealed record ChangePasswordRequest(
    string CurrentPassword,
    string NewPassword);
