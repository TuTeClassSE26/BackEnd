using TuteClass.Application.Services.AiCredits;
using TuteClass.Application.Services.Assignments.Helpers;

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
        // OCR is charged only after it ran, so refuse it up front when the teacher cannot pay for it.
        await EnsureOcrAffordableAsync(teacherId, EssayAnswerInput.OcrImageCount(answer), cancellationToken);

        string text;
        using (var scope = AiUsageScope.Begin())
        {
            text = await ResolveEssayGradingTextAsync(answer, cancellationToken);
            await ChargeCapturedAiUsageAsync(teacherId, AiFeatures.EssayOcr, scope);
        }

        return text;
    }

    /// <summary>
    /// Refuses OCR work before it starts when there is no AI plan or too few credits for
    /// <paramref name="images"/> images. A teacher with a plan keeps working inside a billed AI call.
    /// </summary>
    private async Task EnsureOcrAffordableAsync(Guid teacherId, int images, CancellationToken cancellationToken)
    {
        if (aiCreditService is null || images <= 0 || AiUsageScope.IsBillingActive) return;
        await aiCreditService.EnsureAvailableAsync(
            teacherId, aiCreditService.Estimate(AiFeatures.EssayOcr) * images, cancellationToken);
    }

    /// <summary>Runs a direct AI call charged to <paramref name="teacherId"/>.</summary>
    private async Task<T> RunWithAiCreditsAsync<T>(
        Guid teacherId, string feature, int units, Func<CancellationToken, Task<T>> call, CancellationToken cancellationToken)
    {
        if (aiCreditService is null) return await call(cancellationToken);

        return await aiCreditService.RunAsync(teacherId, feature, units, call, cancellationToken);
    }
}
