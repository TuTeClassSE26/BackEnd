namespace TuteClass.Application.Services.Admin.Models;

public sealed record AdminOverviewDto(
    int TotalUsers,
    int TotalTeachers,
    int TotalStudents,
    int ActiveUsers,
    int TotalClasses,
    int ActiveClasses,
    long TotalRevenueVnd,
    long MonthRevenueVnd,
    int TotalAiRequests,
    int PendingSubjectRequests,
    IReadOnlyList<AdminRevenueChartPoint> RevenueChart,
    IReadOnlyList<AdminUserGrowthChartPoint> UserGrowthChart,
    AdminPlanSummary Plans,
    decimal MonthAiCostUsd,
    long MonthAiCostVnd,
    long TotalAiCostVnd
);

/// <summary>Teachers by current plan, plus the two groups an admin should follow up on.</summary>
public sealed record AdminPlanSummary(
    int Free,
    int Monthly,
    int Yearly,
    int ExpiringSoon,
    int LowCredits,
    long MonthlyCreditsGranted,
    long MonthlyCreditsUsed,
    long YearlyCreditsGranted,
    long YearlyCreditsUsed
);

public sealed record AdminRevenueChartPoint(
    string Month,
    long RevenueVnd,
    long AiCostVnd
);

public sealed record AdminUserGrowthChartPoint(
    string Month,
    int Teachers,
    int Students
);

