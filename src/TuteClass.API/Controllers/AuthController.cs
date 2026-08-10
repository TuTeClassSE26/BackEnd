using MediatR;
using Microsoft.AspNetCore.Mvc;
using TuteClass.Application.Features.Auth.Commands.ForgotPassword;
using TuteClass.Application.Features.Auth.Commands.GoogleLogin;
using TuteClass.Application.Features.Auth.Commands.RequestEmailVerification;
using TuteClass.Application.Features.Auth.Commands.ResetPassword;
using TuteClass.Application.Features.Auth.Commands.VerifyEmail;
using TuteClass.Application.Features.Auth.DTOs;

namespace TuteClass.API.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(ISender sender) : ControllerBase
{
    [HttpPost("email-verification")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> RequestEmailVerification(
        [FromBody] RequestEmailVerificationRequest request,
        CancellationToken cancellationToken)
    {
        await sender.Send(new RequestEmailVerificationCommand(request.Email), cancellationToken);
        return NoContent();
    }

    [HttpPost("verify-email")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> VerifyEmail(
        [FromBody] VerifyEmailRequest request,
        CancellationToken cancellationToken)
    {
        await sender.Send(new VerifyEmailCommand(request.Token), cancellationToken);
        return NoContent();
    }

    [HttpPost("forgot-password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ForgotPassword(
        [FromBody] ForgotPasswordRequest request,
        CancellationToken cancellationToken)
    {
        await sender.Send(new ForgotPasswordCommand(request.Email), cancellationToken);
        return NoContent();
    }

    [HttpPost("reset-password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ResetPassword(
        [FromBody] ResetPasswordRequest request,
        CancellationToken cancellationToken)
    {
        await sender.Send(new ResetPasswordCommand(request.Token, request.NewPassword), cancellationToken);
        return NoContent();
    }

    [HttpPost("google")]
    [ProducesResponseType(typeof(AuthResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AuthResultDto>> GoogleLogin(
        [FromBody] GoogleLoginRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GoogleLoginCommand(request.IdToken), cancellationToken);
        return Ok(result);
    }
}

public sealed record RequestEmailVerificationRequest(string Email);

public sealed record VerifyEmailRequest(string Token);

public sealed record ForgotPasswordRequest(string Email);

public sealed record ResetPasswordRequest(string Token, string NewPassword);

public sealed record GoogleLoginRequest(string IdToken);
