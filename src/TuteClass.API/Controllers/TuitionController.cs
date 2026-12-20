using TuteClass.API.Contracts.Tuition;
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
    [HttpPost("classes/{classId:guid}/preview-settings")]
    public Task<IReadOnlyList<TuitionSettingsPreviewRow>> PreviewSettings(Guid classId, TuitionSettingsPreviewRequest input, CancellationToken ct) =>
        service.PreviewSettingsAsync(classId, new(input.FeeType, input.FeeAmount, input.CycleSessions), ct);
    [HttpGet("classes/{classId:guid}/students/{studentId:guid}/dates")]
    public Task<TuitionDatesDto> Dates(Guid classId, Guid studentId, [FromQuery] Guid? invoiceId, CancellationToken ct) => service.GetDatesAsync(classId, studentId, ct, invoiceId);
    [HttpPost("classes/{classId:guid}/students/{studentId:guid}/preview-dates")]
    public Task<TuitionDatesPreview> PreviewDates(Guid classId, Guid studentId, TuitionDatesRequest input, CancellationToken ct) =>
        service.ChangeDatesAsync(classId, studentId, new(input.StartDate, input.EndDate, input.Reason, InvoiceId: input.InvoiceId), true, ct);
    [HttpPut("classes/{classId:guid}/students/{studentId:guid}/dates")]
    public Task<TuitionDatesPreview> ChangeDates(Guid classId, Guid studentId, TuitionDatesRequest input, CancellationToken ct) =>
        service.ChangeDatesAsync(classId, studentId, new(input.StartDate, input.EndDate, input.Reason, input.ExpectedFingerprint, input.InvoiceId), false, ct);
    [HttpGet("banks")]
    public IReadOnlyList<TuitionBank> Banks() => TuitionBanks.All;
    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public Task<IReadOnlyList<TuitionInvoiceDto>> List([FromQuery] Guid? classId, CancellationToken ct) => service.ListAsync(classId, ct);
    [HttpGet("{invoiceId:guid}/checkout")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public Task<TuitionCheckoutDto> Checkout(Guid invoiceId, CancellationToken ct) => service.CheckoutAsync(invoiceId, ct);
    [HttpPost("{invoiceId:guid}/report-transfer")]
    public async Task<IActionResult> Report(Guid invoiceId, ReportTransferRequest input, CancellationToken ct) { await service.ReportTransferAsync(invoiceId, new ReportTransferInput(input.BankBin, input.AccountNumber, input.AccountHolder), ct); return NoContent(); }
    [HttpPost("{invoiceId:guid}/received")]
    public async Task<IActionResult> Received(Guid invoiceId, CancellationToken ct) { await service.ReviewAsync(invoiceId, true, ct); return NoContent(); }
    [HttpPost("{invoiceId:guid}/not-received")]
    public async Task<IActionResult> NotReceived(Guid invoiceId, CancellationToken ct) { await service.ReviewAsync(invoiceId, false, ct); return NoContent(); }
    [HttpPost("{invoiceId:guid}/cash")]
    public async Task<IActionResult> Cash(Guid invoiceId, CancellationToken ct) { await service.ReceiveCashAsync(invoiceId, ct); return NoContent(); }
    [HttpPut("{invoiceId:guid}/due-date")]
    public async Task<IActionResult> DueDate(Guid invoiceId, TuitionDueDateRequest input, CancellationToken ct) { await service.ChangeDueDateAsync(invoiceId, input.DueDate, ct); return NoContent(); }
}
