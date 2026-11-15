using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.Application.Services.Admin;
using TuteClass.Application.Services.Admin.Models;
using TuteClass.Application.Services.AiCredits;
using TuteClass.Domain.Enums;

namespace TuteClass.API.Controllers;

[ApiController]
[Authorize(Roles = RoleNames.Admin)]
[Route("api/admin")]
public sealed class AdminController(IAdminService adminService) : ControllerBase
{
    [HttpGet("overview")]
    [ProducesResponseType(typeof(AdminOverviewDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetOverview(CancellationToken cancellationToken)
    {
        var result = await adminService.GetOverviewAsync(cancellationToken);
        return Ok(result);
    }

    [HttpGet("users")]
    [ProducesResponseType(typeof(AdminPagedResult<AdminUserDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetUsers(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string? search = null,
        [FromQuery] string? role = null,
        [FromQuery] string? status = null,
        CancellationToken cancellationToken = default)
    {
        var result = await adminService.GetUsersAsync(page, pageSize, search, role, status, cancellationToken);
        return Ok(result);
    }

    [HttpGet("users/{userId:guid}")]
    [ProducesResponseType(typeof(AdminUserDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetUserDetail(Guid userId, CancellationToken cancellationToken)
    {
        var user = await adminService.GetUserDetailAsync(userId, cancellationToken);
        if (user == null) return NotFound();
        return Ok(user);
    }

    [HttpPut("users/{userId:guid}/status")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateUserStatus(
        Guid userId,
        [FromBody] UpdateUserStatusRequest request,
        CancellationToken cancellationToken)
    {
        var success = await adminService.UpdateUserStatusAsync(userId, request.Status, cancellationToken);
        if (!success) return NotFound();
        return Ok(new { success = true });
    }

    [HttpPost("users/{userId:guid}/reset-password")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ResetPassword(
        Guid userId,
        [FromBody] AdminResetPasswordRequest request,
        CancellationToken cancellationToken)
    {
        var success = await adminService.ResetUserPasswordAsync(userId, request.NewPassword, cancellationToken);
        if (!success) return NotFound();
        return Ok(new { success = true, message = "Đặt lại mật khẩu thành công." });
    }

    [HttpPost("users")]
    [ProducesResponseType(typeof(AdminUserDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateUser(
        [FromBody] AdminCreateUserInput request,
        CancellationToken cancellationToken)
    {
        var user = await adminService.CreateUserAsync(request, cancellationToken);
        return CreatedAtAction(nameof(GetUserDetail), new { userId = user.UserId }, user);
    }

    [HttpDelete("users/{userId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteUser(Guid userId, CancellationToken cancellationToken)
    {
        var success = await adminService.DeleteUserAsync(userId, cancellationToken);
        if (!success) return NotFound();
        return NoContent();
    }

    [HttpGet("users/{userId:guid}/ai-credits")]
    [ProducesResponseType(typeof(AiCreditBalanceDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> GetTeacherAiCredits(
        Guid userId, [FromServices] IAiCreditService credits, CancellationToken cancellationToken)
        => await credits.GetBalanceForUserAsync(userId, cancellationToken) is { } balance ? Ok(balance) : NoContent();

    [HttpPut("users/{userId:guid}/ai-credits")]
    [ProducesResponseType(typeof(AiCreditBalanceDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> SetTeacherAiCredits(
        Guid userId,
        [FromBody] SetAiCreditLimitRequest request,
        [FromServices] IAiCreditService credits,
        CancellationToken cancellationToken)
        => Ok(await credits.SetLimitForUserAsync(userId, request.Limit, cancellationToken));

    [HttpGet("classes")]
    [ProducesResponseType(typeof(AdminPagedResult<AdminClassDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetClasses(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string? search = null,
        [FromQuery] string? status = null,
        CancellationToken cancellationToken = default)
    {
        var result = await adminService.GetClassesAsync(page, pageSize, search, status, cancellationToken);
        return Ok(result);
    }

    [HttpPut("classes/{classId:guid}/status")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateClassStatus(
        Guid classId,
        [FromBody] UpdateClassStatusRequest request,
        CancellationToken cancellationToken)
    {
        var success = await adminService.UpdateClassStatusAsync(classId, request.Status, cancellationToken);
        if (!success) return NotFound();
        return Ok(new { success = true });
    }

    [HttpGet("subscriptions")]
    [ProducesResponseType(typeof(AdminPagedResult<AdminSubscriptionOrderDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSubscriptionOrders(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string? status = null,
        [FromQuery] string? search = null,
        CancellationToken cancellationToken = default)
    {
        var result = await adminService.GetSubscriptionOrdersAsync(page, pageSize, status, search, cancellationToken);
        return Ok(result);
    }

    [HttpPost("subscriptions/{orderId:guid}/approve")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ApproveSubscriptionOrder(Guid orderId, CancellationToken cancellationToken)
    {
        var success = await adminService.ApproveSubscriptionOrderAsync(orderId, cancellationToken);
        if (!success) return NotFound();
        return Ok(new { success = true });
    }

    [HttpPost("subscriptions/{orderId:guid}/reject")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RejectSubscriptionOrder(Guid orderId, CancellationToken cancellationToken)
    {
        var success = await adminService.RejectSubscriptionOrderAsync(orderId, cancellationToken);
        if (!success) return NotFound();
        return Ok(new { success = true });
    }

    [HttpGet("ai-requests")]
    [ProducesResponseType(typeof(AdminPagedResult<AdminAiRequestDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAiRequests(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        CancellationToken cancellationToken = default)
    {
        var result = await adminService.GetAiRequestsAsync(page, pageSize, search, cancellationToken);
        return Ok(result);
    }
}

public sealed record UpdateUserStatusRequest(string Status);
public sealed record AdminResetPasswordRequest(string NewPassword);
public sealed record UpdateClassStatusRequest(string Status);
public sealed record SetAiCreditLimitRequest(int Limit);

