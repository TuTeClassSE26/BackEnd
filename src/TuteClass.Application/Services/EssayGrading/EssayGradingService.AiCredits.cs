using TuteClass.Application.Services.AiCredits;

namespace TuteClass.Application.Services.EssayGrading;

public sealed partial class EssayGradingService
{
    /// <summary>
    /// Bills one public AI entry point to the calling teacher. Nested entry points (grading that
    /// runs OCR or rubric generation) are paid by the outermost one.
    /// </summary>
    private async Task<T> RunChargedAsync<T>(
        string feature, int units, Func<CancellationToken, Task<T>> call, CancellationToken cancellationToken)
    {
        if (aiCredits is null || AiUsageScope.IsBillingActive) return await call(cancellationToken);

        var teacherId = await CurrentTeacherIdAsync(cancellationToken);
        // Every route of this service is teacher-only; without a teacher there is nobody to bill.
        if (teacherId is null) return await call(cancellationToken);

        return await aiCredits.RunAsync(teacherId.Value, feature, units, call, cancellationToken);
    }

    private async Task<AiCreditHold> HoldAiCreditsAsync(
        string feature, int units, Guid outboxMessageId, CancellationToken cancellationToken)
    {
        if (aiCredits is null) return AiCreditHold.None;
        var teacherId = await CurrentTeacherIdAsync(cancellationToken)
            ?? throw new TuteClass.Application.Common.Exceptions.ForbiddenException("Chỉ giáo viên mới dùng được tính năng AI này.");
        return await AiCreditHold.ReserveAsync(aiCredits, teacherId, feature, units, outboxMessageId, logger, cancellationToken);
    }

    private async Task<Guid?> CurrentTeacherIdAsync(CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId) return null;
        var profile = await userRepository.GetTeacherProfileByUserIdAsync(userId, cancellationToken);
        return profile?.TeacherId;
    }
}
