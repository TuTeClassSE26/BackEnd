using TuteClass.Domain.Entities.Subscriptions;

namespace TuteClass.Application.IRepository;

public interface ITeacherSubscriptionRepository
{
    Task LockTeacherAsync(Guid teacherId, CancellationToken ct);
    Task<IReadOnlyList<TeacherSubscription>> GetUpcomingAsync(Guid teacherId, DateTime now, CancellationToken ct);
    Task<IReadOnlyList<TeacherSubscription>> GetByOrderIdsAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken ct);
    /// <summary>Teachers with an active AI plan now: per plan, ending within <paramref name="expiringDays"/> days, and under <paramref name="lowCreditsPercent"/>% credits left.</summary>
    Task<ActivePlanStats> GetActivePlanStatsAsync(
        DateTime now, int expiringDays, int lowCreditsPercent, CancellationToken ct);
    /// <summary>AI-enabled periods running at <paramref name="now"/> for the given teachers, earliest first.</summary>
    Task<IReadOnlyList<TeacherSubscription>> GetActiveAiPeriodsAsync(
        IReadOnlyCollection<Guid> teacherIds, DateTime now, CancellationToken ct);
    /// <summary>The AI-enabled period running at <paramref name="now"/>, tracked so credits can be added to it; null when none.</summary>
    Task<TeacherSubscription?> GetActiveAiPeriodForUpdateAsync(Guid teacherId, DateTime now, CancellationToken ct);
    void Add(TeacherSubscription subscription);
}

/// <summary>Teachers on an active AI plan right now, with the AI credits each paid plan granted and consumed.</summary>
public sealed record ActivePlanStats(
    int Monthly,
    int Yearly,
    int ExpiringSoon,
    int LowCredits,
    long MonthlyCreditsGranted,
    long MonthlyCreditsUsed,
    long YearlyCreditsGranted,
    long YearlyCreditsUsed);
