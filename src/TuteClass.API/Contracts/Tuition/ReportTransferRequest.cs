namespace TuteClass.API.Contracts.Tuition;

public sealed record ReportTransferRequest(string BankBin, string AccountNumber, string AccountHolder);
public sealed record TuitionDueDateRequest(DateOnly DueDate);
public sealed record TuitionDatesRequest(DateOnly StartDate, DateOnly? EndDate, string Reason, string? ExpectedFingerprint = null, Guid? InvoiceId = null);
public sealed record TuitionSettingsPreviewRequest(string FeeType, decimal FeeAmount, int CycleSessions);
