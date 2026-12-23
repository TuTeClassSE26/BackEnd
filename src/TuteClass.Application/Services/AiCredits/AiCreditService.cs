using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Entities.Ai;
using TuteClass.Domain.Entities.Subscriptions;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.AiCredits;

public sealed class AiCreditService(
    IAiCreditRepository repository,
    ITeacherSubscriptionRepository subscriptions,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IDateTime clock,
    IOptions<AiCreditOptions> options,
    ILogger<AiCreditService> logger) : IAiCreditService
{
    public const string InsufficientCode = "AI_CREDITS_INSUFFICIENT";
    private const string NoAiPlanMessage = "Cần gói Tháng hoặc Năm còn hiệu lực để sử dụng AI.";
    private const int ExpiryBatchSize = 50;

    private AiCreditOptions Options => options.Value;

    public int Estimate(string feature, int units = 0) => Options.Estimate(feature, units);

    public async Task<AiCreditEstimateDto> EstimateForCurrentTeacherAsync(string feature, int units, CancellationToken ct)
    {
        var teacherId = await CurrentTeacherIdAsync(ct);
        var balance = await GetBalanceAsync(teacherId, ct);
        return new AiCreditEstimateDto(feature, units, Estimate(feature, units), balance?.Available);
    }

    public async Task<AiCreditBalanceDto?> GetBalanceAsync(Guid teacherId, CancellationToken ct)
    {
        var period = await repository.GetActivePeriodAsync(teacherId, clock.UtcNow, ct);
        return period is null ? null : Map(period);
    }

    public async Task<AiCreditBalanceDto?> GetMyBalanceAsync(CancellationToken ct)
        => await GetBalanceAsync(await CurrentTeacherIdAsync(ct), ct);

    public Task<Guid> ReserveAsync(Guid teacherId, string feature, int units, Guid? referenceId, CancellationToken ct)
        => ReserveAsync(teacherId, feature, units, referenceId, allowOverdraft: false, ct);

    public async Task<Guid> ReserveAsync(
        Guid teacherId, string feature, int units, Guid? referenceId, bool allowOverdraft, CancellationToken ct)
    {
        var estimate = Estimate(feature, units);
        var requestedBy = currentUser.UserId
            ?? await repository.GetTeacherUserIdAsync(teacherId, ct)
            ?? throw new NotFoundException("TeacherProfile", teacherId);
        var reservationId = Guid.NewGuid();

        await unitOfWork.ExecuteInLockingTransactionAsync(async token =>
        {
            // Same teacher row lock as subscription grants: holds from parallel requests serialize here,
            // so two AI features started together cannot both spend the last credits.
            await subscriptions.LockTeacherAsync(teacherId, token);
            var now = clock.UtcNow;
            var period = await repository.GetActivePeriodAsync(teacherId, now, token)
                ?? throw new ForbiddenException(NoAiPlanMessage);

            if (!allowOverdraft) ThrowIfInsufficient(period, estimate);

            period.AiCreditsReserved += estimate;
            repository.AddReservation(new AiCreditReservation
            {
                ReservationId = reservationId,
                TeacherId = teacherId,
                TeacherSubscriptionId = period.TeacherSubscriptionId,
                RequestedByUserId = requestedBy,
                Feature = feature,
                ReferenceId = referenceId,
                EstimatedCredits = estimate,
                CreatedAt = now,
                ExpiresAt = now.AddMinutes(referenceId is null ? Options.CallReservationMinutes : Options.JobReservationMinutes),
            });
            await unitOfWork.SaveChangesAsync(token);
        }, ct);

        return reservationId;
    }

    public async Task EnsureAvailableAsync(Guid teacherId, int credits, CancellationToken ct)
    {
        var period = await repository.GetActivePeriodAsync(teacherId, clock.UtcNow, ct)
            ?? throw new ForbiddenException(NoAiPlanMessage);
        ThrowIfInsufficient(period, Math.Max(1, credits));
    }

    private static void ThrowIfInsufficient(TeacherSubscription period, int needed)
    {
        if (period.AiCreditsAvailable >= needed) return;
        throw new ConflictException(
            $"Không đủ điểm AI: cần khoảng {needed:N0} điểm, còn {period.AiCreditsAvailable:N0} điểm. " +
            "Hãy chờ các tác vụ AI đang chạy hoàn tất hoặc mua thêm điểm AI trong trang Gói dịch vụ.",
            InsufficientCode);
    }

    public Task SettleAsync(Guid reservationId, AiUsage usage, bool usageReported, CancellationToken ct)
        => FinishAsync(reservationId, usage, usageReported, succeeded: true, estimateWhenUnreported: true, ct);

    public Task ReleaseAsync(Guid reservationId, AiUsage usage, CancellationToken ct)
        => FinishAsync(reservationId, usage, usageReported: !usage.IsEmpty, succeeded: false, estimateWhenUnreported: false, ct);

    public async Task CompleteJobAsync(Guid referenceId, AiUsage? usage, bool succeeded, CancellationToken ct)
    {
        var key = await repository.FindReservationKeyByReferenceAsync(referenceId, ct);
        if (key is null) return; // Job started before credits existed, or not a billed feature.
        // A job event without usage headers still did AI work: bill the estimate rather than nothing.
        await FinishAsync(key.Value.ReservationId, usage ?? AiUsage.None, usage is not null, succeeded,
            estimateWhenUnreported: true, ct);
    }

    public async Task<T> RunAsync<T>(
        Guid teacherId, string feature, int units, Func<CancellationToken, Task<T>> call, CancellationToken ct)
    {
        // An enclosing billed operation pays for nested AI calls (e.g. grading that runs OCR first).
        if (AiUsageScope.IsBillingActive) return await call(ct);

        var reservationId = await ReserveAsync(teacherId, feature, units, referenceId: null, ct);
        using var scope = AiUsageScope.BeginBilling();
        T result;
        try
        {
            result = await call(ct);
        }
        catch
        {
            await SafeFinishAsync(reservationId, scope.Usage, scope.Reported, succeeded: false);
            throw;
        }

        await SafeFinishAsync(reservationId, scope.Usage, scope.Reported, succeeded: true);
        return result;
    }

    public async Task ChargeUsageAsync(Guid teacherId, string feature, AiUsage usage, CancellationToken ct)
    {
        if (usage.IsEmpty && usage.CostUsd <= 0) return;
        var credits = Options.ToCredits(usage);
        var requestedBy = currentUser.UserId ?? await repository.GetTeacherUserIdAsync(teacherId, ct);

        await unitOfWork.ExecuteInLockingTransactionAsync(async token =>
        {
            await subscriptions.LockTeacherAsync(teacherId, token);
            var period = await repository.GetActivePeriodAsync(teacherId, clock.UtcNow, token);
            if (period is null)
            {
                logger.LogWarning("Uncharged {Feature} usage for teacher {TeacherId}: no active AI period.", feature, teacherId);
                return;
            }

            period.AiCreditsUsed += credits;
            if (requestedBy is not null)
            {
                repository.AddUsageLog(new AIRequest
                {
                    UserId = requestedBy.Value,
                    FeatureType = feature,
                    Prompt = string.Empty,
                    TokenUsed = usage.TotalTokens,
                    Cost = Math.Round(usage.CostUsd, 4),
                    CreatedAt = clock.UtcNow,
                });
            }

            await unitOfWork.SaveChangesAsync(token);
        }, ct);
    }

    public async Task<int> ExpireStaleAsync(CancellationToken ct)
    {
        var ids = await repository.ListExpiredReservationIdsAsync(clock.UtcNow, ExpiryBatchSize, ct);
        var expired = 0;
        foreach (var id in ids)
        {
            var key = await repository.FindReservationKeyAsync(id, ct);
            if (key is null) continue;
            await unitOfWork.ExecuteInLockingTransactionAsync(async token =>
            {
                await subscriptions.LockTeacherAsync(key.Value.TeacherId, token);
                var reservation = await repository.GetReservationAsync(id, token);
                if (reservation is not { Status: AiCreditReservationStatus.Reserved } || reservation.ExpiresAt > clock.UtcNow)
                    return;

                var period = await repository.GetPeriodAsync(reservation.TeacherSubscriptionId, token);
                if (period is not null)
                    period.AiCreditsReserved = Math.Max(0, period.AiCreditsReserved - reservation.EstimatedCredits);
                reservation.Status = AiCreditReservationStatus.Expired;
                reservation.CompletedAt = clock.UtcNow;
                await unitOfWork.SaveChangesAsync(token);
                expired++;
            }, ct);
        }

        if (expired > 0) logger.LogWarning("Expired {Count} AI credit holds without a result.", expired);
        return expired;
    }

    public async Task<AiCreditBalanceDto?> GetBalanceForUserAsync(Guid userId, CancellationToken ct)
    {
        var teacherId = await repository.GetTeacherIdByUserIdAsync(userId, ct)
            ?? throw new BadRequestException("Tài khoản này không phải giáo viên.");
        return await GetBalanceAsync(teacherId, ct);
    }

    public async Task<AiCreditBalanceDto> SetLimitForUserAsync(Guid userId, int limit, CancellationToken ct)
    {
        if (limit < 0 || limit > 100_000_000)
            throw new BadRequestException("Hạn mức điểm AI phải từ 0 đến 100.000.000.");

        var teacherId = await repository.GetTeacherIdByUserIdAsync(userId, ct)
            ?? throw new BadRequestException("Tài khoản này không phải giáo viên.");

        AiCreditBalanceDto? result = null;
        await unitOfWork.ExecuteInLockingTransactionAsync(async token =>
        {
            await subscriptions.LockTeacherAsync(teacherId, token);
            var period = await repository.GetActivePeriodAsync(teacherId, clock.UtcNow, token)
                ?? throw new ConflictException("Giáo viên chưa có gói AI còn hiệu lực để chỉnh điểm.", "NO_ACTIVE_AI_PERIOD");
            period.AiCreditLimit = limit;
            await unitOfWork.SaveChangesAsync(token);
            result = Map(period);
        }, ct);

        logger.LogInformation("Admin {AdminId} set AI credit limit of teacher {TeacherId} to {Limit}.",
            currentUser.UserId, teacherId, limit);
        return result!;
    }

    private static readonly TimeSpan FigureMergeWindow = TimeSpan.FromMinutes(30);

    private async Task FinishAsync(
        Guid reservationId, AiUsage usage, bool usageReported, bool succeeded, bool estimateWhenUnreported, CancellationToken ct)
    {
        var key = await repository.FindReservationKeyAsync(reservationId, ct);
        if (key is null) return;

        await unitOfWork.ExecuteInLockingTransactionAsync(async token =>
        {
            await subscriptions.LockTeacherAsync(key.Value.TeacherId, token);
            var reservation = await repository.GetReservationAsync(reservationId, token);
            // Settled/Released are final, so duplicate terminal events or retries charge once.
            if (reservation is null || reservation.Status is AiCreditReservationStatus.Settled or AiCreditReservationStatus.Released)
                return;

            var period = await repository.GetPeriodAsync(reservation.TeacherSubscriptionId, token);
            // Direct calls observe every AI response, so "nothing reported" means no AI call happened.
            // Jobs may lack headers (older AI service): bill their estimate rather than free work.
            var charged = usageReported
                ? Options.ToCredits(usage)
                : succeeded && estimateWhenUnreported ? reservation.EstimatedCredits : 0;

            if (period is not null)
            {
                if (reservation.Status == AiCreditReservationStatus.Reserved)
                    period.AiCreditsReserved = Math.Max(0, period.AiCreditsReserved - reservation.EstimatedCredits);
                // A small overrun past the limit is accepted; the next hold is simply refused.
                period.AiCreditsUsed += charged;
            }

            var now = clock.UtcNow;
            reservation.Status = succeeded || charged > 0 ? AiCreditReservationStatus.Settled : AiCreditReservationStatus.Released;
            reservation.ChargedCredits = charged;
            reservation.InputTokens = usage.InputTokens;
            reservation.OutputTokens = usage.OutputTokens;
            reservation.CostUsd = usageReported ? usage.CostUsd : null;
            reservation.CompletedAt = now;

            if (charged > 0 || usageReported)
                await LogUsageAsync(reservation, usage, usageReported, now, token);

            await unitOfWork.SaveChangesAsync(token);
        }, ct);
    }

    /// <summary>
    /// Question figures are part of generating an assignment, so their usage is added to that generation's
    /// history line. Credits are unaffected: each call still settles its own reservation.
    /// </summary>
    private async Task LogUsageAsync(
        AiCreditReservation reservation, AiUsage usage, bool usageReported, DateTime now, CancellationToken ct)
    {
        var feature = reservation.Feature;
        decimal? cost = usageReported ? Math.Round(usage.CostUsd, 4) : null;
        if (feature == AiFeatures.StemVisual)
        {
            // A figure that never reached the model has nothing to show.
            if (usage.IsEmpty && cost is null or 0) return;
            feature = AiFeatures.AssignmentGenerate;
            var generation = await repository.FindLatestUsageLogAsync(
                reservation.RequestedByUserId, feature, now - FigureMergeWindow, ct);
            if (generation is not null)
            {
                generation.TokenUsed += usage.TotalTokens;
                if (cost is not null) generation.Cost = (generation.Cost ?? 0) + cost;
                return;
            }
        }

        repository.AddUsageLog(new AIRequest
        {
            UserId = reservation.RequestedByUserId,
            FeatureType = feature,
            Prompt = string.Empty,
            TokenUsed = usage.TotalTokens,
            Cost = cost,
            CreatedAt = now,
        });
    }

    /// <summary>Settlement must never turn a finished AI call into an error for the user.</summary>
    private async Task SafeFinishAsync(Guid reservationId, AiUsage usage, bool reported, bool succeeded)
    {
        try
        {
            await FinishAsync(reservationId, usage, reported, succeeded, estimateWhenUnreported: false, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to settle AI credit reservation {ReservationId}; the expiry job will return the hold.",
                reservationId);
        }
    }

    private async Task<Guid> CurrentTeacherIdAsync(CancellationToken ct)
    {
        var userId = currentUser.UserId ?? throw new UnauthorizedException();
        return await repository.GetTeacherIdByUserIdAsync(userId, ct)
            ?? throw new ForbiddenException("Chỉ giáo viên mới có điểm AI.");
    }

    private static AiCreditBalanceDto Map(TeacherSubscription p) => new(
        p.TeacherSubscriptionId, p.PlanCode.ToString(), p.StartsAt, p.EndsAt,
        p.AiCreditLimit, p.AiCreditsUsed, p.AiCreditsReserved, p.AiCreditsAvailable);
}
