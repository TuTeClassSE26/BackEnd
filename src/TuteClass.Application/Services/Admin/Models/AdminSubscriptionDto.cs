namespace TuteClass.Application.Services.Admin.Models;

public sealed record AdminSubscriptionOrderDto(
    Guid SubscriptionOrderId,
    Guid TeacherId,
    string TeacherFullName,
    string TeacherEmail,
    string PlanName,
    string PlanCode,
    int AmountVnd,
    int DurationMonths,
    bool AllowsAi,
    string Status,
    long OrderCode,
    DateTime? PaidAt,
    DateTime ExpiresAt,
    DateTime CreatedAt,
    string? ReviewReason,
    long PaidAmountVnd
);

