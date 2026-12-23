using TuteClass.Application.Services.Tuition.Models;

namespace TuteClass.Application.Services.Tuition;

/// <summary>
/// Tuition use cases. Add methods here — do not create another service for this module.
/// </summary>
public interface ITuitionService
{
    Task<IReadOnlyList<TuitionInvoiceDto>> ListAsync(Guid? classId, CancellationToken ct);
    Task<TuitionCheckoutDto> CheckoutAsync(Guid invoiceId, CancellationToken ct);
    Task ReportTransferAsync(Guid invoiceId, ReportTransferInput input, CancellationToken ct);
    Task ReviewAsync(Guid invoiceId, bool received, CancellationToken ct);
    Task ReceiveCashAsync(Guid invoiceId, CancellationToken ct);
    Task ChangeDueDateAsync(Guid invoiceId, DateOnly dueDate, CancellationToken ct);
    Task ReconcileAsync(CancellationToken ct);
    Task<TuitionDatesDto> GetDatesAsync(Guid classId, Guid studentId, CancellationToken ct, Guid? invoiceId = null);
    Task<TuitionDatesPreview> ChangeDatesAsync(Guid classId, Guid studentId, TuitionDatesInput input, bool preview, CancellationToken ct);
    Task<IReadOnlyList<TuitionSettingsPreviewRow>> PreviewSettingsAsync(Guid classId, TuitionSettingsPreviewInput input, CancellationToken ct);
}
