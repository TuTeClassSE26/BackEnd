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
    IReadOnlyList<AdminUserGrowthChartPoint> UserGrowthChart
);

public sealed record AdminRevenueChartPoint(
    string Month,
    long RevenueVnd
);

public sealed record AdminUserGrowthChartPoint(
    string Month,
    int Teachers,
    int Students
);

