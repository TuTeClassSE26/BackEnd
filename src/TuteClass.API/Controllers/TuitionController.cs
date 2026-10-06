using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.Application.Services.Tuition;
using TuteClass.Application.Services.Tuition.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.API.Controllers;

[Authorize]
[ApiController]
[Route("api/tuition")]
public sealed class TuitionController(ITuitionService service) : ControllerBase
{
    [HttpGet("banks")]
    public IReadOnlyList<TuitionBank> Banks() => TuitionBanks.All;
    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public Task<IReadOnlyList<TuitionInvoiceDto>> List([FromQuery] Guid? classId, CancellationToken ct) => service.ListAsync(classId, ct);
    [HttpGet("{invoiceId:guid}/checkout")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public Task<TuitionCheckoutDto> Checkout(Guid invoiceId, CancellationToken ct) => service.CheckoutAsync(invoiceId, ct);
    [HttpPost("{invoiceId:guid}/report-transfer")]
    public async Task<IActionResult> Report(Guid invoiceId, ReportTransferInput input, CancellationToken ct) { await service.ReportTransferAsync(invoiceId, input, ct); return NoContent(); }
    [HttpPost("{invoiceId:guid}/received")]
    public async Task<IActionResult> Received(Guid invoiceId, CancellationToken ct) { await service.ReviewAsync(invoiceId, true, ct); return NoContent(); }
    [HttpPost("{invoiceId:guid}/not-received")]
    public async Task<IActionResult> NotReceived(Guid invoiceId, CancellationToken ct) { await service.ReviewAsync(invoiceId, false, ct); return NoContent(); }
    [HttpPost("{invoiceId:guid}/cash")]
    public async Task<IActionResult> Cash(Guid invoiceId, CancellationToken ct) { await service.ReceiveCashAsync(invoiceId, ct); return NoContent(); }
}
