namespace TuteClass.Application.Services.Admin.Models;

public sealed record AdminUserDto(
    Guid UserId,
    string FullName,
    string Email,
    string? Phone,
    string? AvatarUrl,
    string RoleName,
    string Status,
    bool EmailVerified,
    DateTime CreatedAt,
    DateTime? LastLoginAt,
    // Teacher accounts only: "Free" when no AI plan is running, otherwise the plan code.
    string? PlanCode = null,
    DateTime? PlanEndsAt = null,
    int? AiCreditLimit = null,
    int? AiCreditsAvailable = null
);

/// <summary>Plan filter values of the admin user list and the thresholds behind them.</summary>
public static class AdminPlanFilters
{
    public const int ExpiringSoonDays = 7;
    public const int LowCreditsPercent = 20;

    public static readonly IReadOnlySet<string> Allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "Free", "Monthly", "Yearly", "ExpiringSoon", "LowCredits" };
}

public sealed record AdminUserDetailDto(
    Guid UserId,
    string FullName,
    string Email,
    string? Phone,
    string? AvatarUrl,
    string RoleName,
    string Status,
    bool EmailVerified,
    DateTime CreatedAt,
    DateTime? LastLoginAt,
    // Teacher specific
    int? TotalClassesTaught,
    // Student specific
    int? TotalClassesEnrolled
);

public sealed record AdminCreateUserInput(
    string FullName,
    string Email,
    string Password,
    string Role,
    string? Phone
);

/// <summary>Headline numbers of the admin user directory: per-role counts, 30-day trend and newest members.</summary>
public sealed record AdminUserStatsDto(
    AdminRoleStatDto Teachers,
    AdminRoleStatDto Students,
    int Unverified,
    int Banned);

public sealed record AdminRoleStatDto(
    int Count,
    int NewThisWeek,
    IReadOnlyList<int> Trend,
    IReadOnlyList<string> Recent);
