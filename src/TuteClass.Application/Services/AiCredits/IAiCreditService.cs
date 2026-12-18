namespace TuteClass.Application.Services.AiCredits;

public sealed record AiCreditBalanceDto(
    Guid TeacherSubscriptionId,
    string PlanCode,
    DateTime StartsAt,
    DateTime EndsAt,
    int Limit,
    int Used,
    int Reserved,
    int Available);

public sealed record AiCreditEstimateDto(string Feature, int Units, int EstimatedCredits, int? Available);

/// <summary>
/// AI credit wallet per teacher subscription period, with hold-then-settle semantics:
/// credits are reserved before an AI call or job starts and charged from the real usage afterwards.
/// </summary>
public interface IAiCreditService
{
    int Estimate(string feature, int units = 0);

    Task<AiCreditEstimateDto> EstimateForCurrentTeacherAsync(string feature, int units, CancellationToken ct);

    /// <summary>Active-period balance of a teacher, or null when no AI-enabled period is active.</summary>
    Task<AiCreditBalanceDto?> GetBalanceAsync(Guid teacherId, CancellationToken ct);

    Task<AiCreditBalanceDto?> GetMyBalanceAsync(CancellationToken ct);

    /// <summary>
    /// Holds the feature's estimated credits on the teacher's active period.
    /// Throws Forbidden without an AI plan and Conflict (AI_CREDITS_INSUFFICIENT) when the balance is too low.
    /// </summary>
    /// <param name="referenceId">Outbox message id when the work is a queued AI job.</param>
    Task<Guid> ReserveAsync(Guid teacherId, string feature, int units, Guid? referenceId, CancellationToken ct);

    /// <summary>
    /// As <see cref="ReserveAsync(Guid,string,int,Guid?,CancellationToken)"/>; with <paramref name="allowOverdraft"/>
    /// the hold is taken even past the balance (follow-up work of a job the teacher already paid to start).
    /// </summary>
    Task<Guid> ReserveAsync(Guid teacherId, string feature, int units, Guid? referenceId, bool allowOverdraft, CancellationToken ct);

    /// <summary>Charges the real usage (or the estimate when the AI reported none) and removes the hold.</summary>
    Task SettleAsync(Guid reservationId, AiUsage usage, bool usageReported, CancellationToken ct);

    /// <summary>Removes the hold after a failure; usage already consumed is still charged.</summary>
    Task ReleaseAsync(Guid reservationId, AiUsage usage, CancellationToken ct);

    /// <summary>Settles or releases the reservation of a queued job from its terminal AI event.</summary>
    Task CompleteJobAsync(Guid referenceId, AiUsage? usage, bool succeeded, CancellationToken ct);

    /// <summary>Reserve → run a direct AI call → settle from the captured usage (release on failure).</summary>
    Task<T> RunAsync<T>(Guid teacherId, string feature, int units, Func<CancellationToken, Task<T>> call, CancellationToken ct);

    /// <summary>
    /// Charges usage that already happened without a hold (incidental AI work such as OCR while
    /// preparing a batch). May overrun the limit slightly; skipped when no AI period is active.
    /// </summary>
    Task ChargeUsageAsync(Guid teacherId, string feature, AiUsage usage, CancellationToken ct);

    /// <summary>
    /// Fails fast, without holding anything, when the teacher has no AI plan or fewer than
    /// <paramref name="credits"/> available. Call before incidental AI work that is charged afterwards (OCR).
    /// </summary>
    Task EnsureAvailableAsync(Guid teacherId, int credits, CancellationToken ct);

    /// <summary>Returns holds whose work never reported back. Returns the number expired.</summary>
    Task<int> ExpireStaleAsync(CancellationToken ct);

    /// <summary>Admin: active-period balance of the teacher account <paramref name="userId"/>.</summary>
    Task<AiCreditBalanceDto?> GetBalanceForUserAsync(Guid userId, CancellationToken ct);

    /// <summary>Admin: sets the credit limit of the teacher's active period (raise or lower).</summary>
    Task<AiCreditBalanceDto> SetLimitForUserAsync(Guid userId, int limit, CancellationToken ct);
}
