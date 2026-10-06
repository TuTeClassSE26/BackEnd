namespace TuteClass.Application.Services.Tuition.Models;

public sealed record ReportTransferInput(string BankBin, string AccountNumber, string AccountHolder);
public sealed record TuitionPaymentDto(Guid PaymentId, string PaymentMethod, string Status,
    DateTime ReportedAt, DateTime? ReviewedAt, Guid ReportedByUserId, Guid? ReviewedByUserId,
    string? BankBin, string? BankAccountNumber, string? BankAccountHolderName, string? TransferContent);
public sealed record TuitionInvoiceDto(Guid InvoiceId, Guid ClassId, string ClassName, Guid StudentId,
    string StudentName, int Month, int Year, int PeriodMonths, decimal Amount, DateTime DueDate,
    string Status, bool IsOverdue, string FeeType, decimal UnitAmount, int Units,
    IReadOnlyList<TuitionPaymentDto> Payments, DateTime PeriodStart, DateTime PeriodEnd, int PeriodNumber, int CycleSessions);
public sealed record TuitionCheckoutDto(Guid InvoiceId, string BankBin, string BankName,
    string AccountNumber, string AccountHolder, decimal Amount, string TransferContent, string QrUrl,
    string QrTransferContent);
