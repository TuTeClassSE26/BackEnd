using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.API.Contracts.Subscriptions;
using TuteClass.Application.Services.AiCredits;
using TuteClass.Application.Services.Subscriptions;
using TuteClass.Application.Services.Subscriptions.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.API.Controllers;

[ApiController]
[Authorize]
[Route("api/subscriptions")]
[ProducesResponseType(StatusCodes.Status400BadRequest)]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
[ProducesResponseType(StatusCodes.Status409Conflict)]
public sealed class SubscriptionsController(ISubscriptionService subscriptions, ISubscriptionPaymentService payments) : ControllerBase
{
    [HttpGet("plans")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(IReadOnlyList<PlanDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Plans(CancellationToken ct) => Ok(await subscriptions.GetPlansAsync(ct));

    [HttpGet("me")]
    [ProducesResponseType(typeof(MySubscriptionDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Mine(CancellationToken ct) => Ok(await subscriptions.GetMineAsync(ct));

    [HttpGet("me/ai-credits")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(AiCreditBalanceDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> MyAiCredits([FromServices] IAiCreditService credits, CancellationToken ct)
        => await credits.GetMyBalanceAsync(ct) is { } balance ? Ok(balance) : NoContent();

    [HttpGet("ai-credits/estimate")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(AiCreditEstimateDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> EstimateAiCredits(
        [FromServices] IAiCreditService credits, [FromQuery] string feature, CancellationToken ct, [FromQuery] int units = 0)
        => Ok(await credits.EstimateForCurrentTeacherAsync(feature, Math.Clamp(units, 0, 1000), ct));

    [HttpPost("orders")]
    [ProducesResponseType(typeof(OrderDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Create(CreateSubscriptionOrderRequest request, CancellationToken ct)
        => Ok(await payments.CreateAsync(new(request.PlanCode, request.RequestId), ct));

    [HttpGet("orders")]
    [ProducesResponseType(typeof(IReadOnlyList<OrderDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Orders(CancellationToken ct, int page = 1, int pageSize = 20)
        => Ok(await payments.ListAsync(page, pageSize, false, null, ct));

    [HttpGet("orders/{id:guid}")]
    [ProducesResponseType(typeof(OrderDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Order(Guid id, CancellationToken ct) => Ok(await payments.GetAsync(id, ct));

    [HttpPost("orders/{id:guid}/refresh")]
    [ProducesResponseType(typeof(OrderDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Refresh(Guid id, CancellationToken ct) => Ok(await payments.RefreshAsync(id, false, ct));

    [HttpPost("orders/{id:guid}/cancel")]
    [ProducesResponseType(typeof(OrderDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken ct) => Ok(await payments.CancelAsync(id, ct));

    [HttpPost("payos/webhook")]
    [AllowAnonymous]
    [RequestSizeLimit(65536)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> Webhook([FromBody] JsonElement payload, CancellationToken ct)
    {
        await payments.HandleWebhookAsync(payload.GetRawText(), ct);
        return Ok();
    }

    [HttpPut("admin/plans/{code}")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType(typeof(PlanDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdatePlan(ServicePlanCode code, UpdateServicePlanRequest request, CancellationToken ct)
        => Ok(await subscriptions.UpdatePlanAsync(new(code, request.PriceVnd, request.IsAvailable, request.AiCreditQuota), ct));

    [HttpGet("admin/orders")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType(typeof(IReadOnlyList<OrderDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> AdminOrders(CancellationToken ct, Guid? teacherId = null, int page = 1, int pageSize = 20)
        => Ok(await payments.ListAsync(page, pageSize, true, teacherId, ct));

    [HttpPost("admin/orders/{id:guid}/refresh")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType(typeof(OrderDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> AdminRefresh(Guid id, CancellationToken ct) => Ok(await payments.RefreshAsync(id, true, ct));

    [HttpGet("admin/teachers/{teacherId:guid}")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType(typeof(MySubscriptionDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Teacher(Guid teacherId, CancellationToken ct) => Ok(await subscriptions.GetTeacherAsync(teacherId, ct));
}
