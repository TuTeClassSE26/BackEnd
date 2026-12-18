namespace TuteClass.Application.Services.Admin.Models;

/// <summary>Revenue of one month split by plan, next to what the AI cost for the same plan's teachers.</summary>
public sealed record AdminRevenueReportDto(
    string Month,
    decimal UsdToVndRate,
    IReadOnlyList<AdminRevenueReportRow> Rows,
    long TotalRevenueVnd,
    long TotalAiCostVnd,
    long TotalMarginVnd
);

/// <param name="PlanCode">Monthly, Yearly, CreditPack (packs sold, no own AI cost), or Other for AI cost outside a paid plan.</param>
public sealed record AdminRevenueReportRow(
    string PlanCode,
    int PaidOrders,
    long RevenueVnd,
    decimal AiCostUsd,
    long AiCostVnd,
    long MarginVnd
);
