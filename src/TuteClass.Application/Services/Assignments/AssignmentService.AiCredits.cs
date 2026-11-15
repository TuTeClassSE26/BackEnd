using TuteClass.Application.Services.AiCredits;

namespace TuteClass.Application.Services.Assignments;

public sealed partial class AssignmentService
{
    /// <summary>Holds credits for an AI job keyed by its outbox message id (no-op without the credit service).</summary>
    private async Task<AiCreditHold> HoldAiCreditsAsync(
        Guid teacherId, string feature, int units, Guid outboxMessageId, CancellationToken cancellationToken)
    {
        // Without the credit service (unit tests), callers keep their existing plan checks.
        if (aiCreditService is null) return AiCreditHold.None;

        return await AiCreditHold.ReserveAsync(
            aiCreditService, teacherId, feature, units, outboxMessageId, logger, cancellationToken);
    }

    /// <summary>Charges AI usage captured by <paramref name="scope"/> (incidental OCR); never fails the caller.</summary>
    private async Task ChargeCapturedAiUsageAsync(Guid teacherId, string feature, AiUsageScope scope)
    {
        if (aiCreditService is null || !scope.Reported || AiUsageScope.IsBillingActive) return;
        try
        {
            await aiCreditService.ChargeUsageAsync(teacherId, feature, scope.Usage, CancellationToken.None);
        }
        catch (Exception ex)
        {
            Microsoft.Extensions.Logging.LoggerExtensions.LogError(logger, ex,
                "Failed to charge {Feature} AI usage for teacher {TeacherId}.", feature, teacherId);
        }
    }

    /// <summary>Resolves essay answer text (OCR for image answers) and charges any OCR usage.</summary>
    private async Task<string> ResolveEssayGradingTextChargedAsync(
        TuteClass.Domain.Entities.Assignments.StudentAnswer? answer, Guid teacherId, CancellationToken cancellationToken)
    {
        string text;
        using (var scope = AiUsageScope.Begin())
        {
            text = await ResolveEssayGradingTextAsync(answer, cancellationToken);
            await ChargeCapturedAiUsageAsync(teacherId, AiFeatures.EssayOcr, scope);
        }

        return text;
    }

    /// <summary>Runs a direct AI call charged to <paramref name="teacherId"/>.</summary>
    private async Task<T> RunWithAiCreditsAsync<T>(
        Guid teacherId, string feature, int units, Func<CancellationToken, Task<T>> call, CancellationToken cancellationToken)
    {
        if (aiCreditService is null) return await call(cancellationToken);

        return await aiCreditService.RunAsync(teacherId, feature, units, call, cancellationToken);
    }
}
