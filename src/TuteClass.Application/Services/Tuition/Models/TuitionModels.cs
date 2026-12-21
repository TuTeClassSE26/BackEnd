namespace TuteClass.Application.Services.Tuition.Models;

public sealed record ReportTransferInput(string BankBin, string AccountNumber, string AccountHolder);
public sealed record TuitionPaymentDto(Guid PaymentId, string PaymentMethod, string Status,
    DateTime ReportedAt, DateTime? ReviewedAt, Guid ReportedByUserId, Guid? ReviewedByUserId,
    string? BankBin, string? BankAccountNumber, string? BankAccountHolderName, string? TransferContent);
public sealed record TuitionInvoiceDto(Guid InvoiceId, Guid ClassId, string ClassName, Guid StudentId,
    string StudentName, int Month, int Year, int PeriodMonths, decimal Amount, DateTime DueDate,
    string Status, bool IsOverdue, string FeeType, decimal UnitAmount, int Units,
    IReadOnlyList<TuitionPaymentDto> Payments, DateTime PeriodStart, DateTime PeriodEnd, int PeriodNumber, int CycleSessions,
    DateTime? ReviewDeadline = null, DateTime? PublishedAt = null, IReadOnlyList<TuitionSessionDto>? Sessions = null);
public sealed record TuitionSessionDto(Guid SessionId, DateTime StartDateTime, decimal UnitAmount);
public sealed record TuitionDatesInput(DateOnly StartDate, DateOnly? EndDate, string Reason, string? ExpectedFingerprint = null, Guid? InvoiceId = null);
/// <summary>
/// StartDate/EndDate are the billing dates for the target unpublished cycle (or student's next cycle if none is open).
/// CycleStartDate/CycleEndDate show the cycle's current effective range; MinStartDate/MinEndDate guard against overlapping
/// already-published invoices.
/// </summary>
public sealed record TuitionDatesDto(DateOnly StartDate, DateOnly? EndDate, DateOnly CycleStartDate,
    DateOnly MinEndDate, int CycleNumber, bool Editable, string? LockedReason,
    DateOnly? CycleEndDate = null, DateOnly? MinStartDate = null, Guid? InvoiceId = null,
    string? Status = null, string? FeeType = null);
public sealed record TuitionDateInvoicePreview(Guid InvoiceId, decimal Before, decimal After, int AddedSessions, int RemovedSessions);
public sealed record TuitionDatesPreview(string Fingerprint, IReadOnlyList<TuitionDateInvoicePreview> Invoices);
public sealed record TuitionSettingsPreviewInput(string FeeType, decimal FeeAmount, int CycleSessions);
public sealed record TuitionSettingsPreviewRow(string StudentName, decimal Before, decimal After, int Units, string Status);
public sealed record TuitionCheckoutDto(Guid InvoiceId, string BankBin, string BankName,
    string AccountNumber, string AccountHolder, decimal Amount, string TransferContent, string QrUrl,
    string QrTransferContent);
