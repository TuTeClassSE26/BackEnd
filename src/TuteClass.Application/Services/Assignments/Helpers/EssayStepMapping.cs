using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Application.Services.EssayGrading.Models;

namespace TuteClass.Application.Services.Assignments.Helpers;

public static class EssayStepMapping
{
    public static StepEvaluationResultDto Map(StepEvaluationDto step)
    {
        EssayDeductionScoring.Calculate(0m, [step.Deduction]);
        if (step.MaxScore.HasValue != step.AwardedScore.HasValue
            || step.MaxScore < 0 || step.AwardedScore < 0 || step.AwardedScore > step.MaxScore)
            throw new BadRequestException("Essay step awardedScore/maxScore must be a valid pair or both null.");
        return new(step.StepIndex, step.StepName ?? string.Empty, step.MaxScore, step.AwardedScore,
            step.Status, step.Feedback ?? string.Empty, step.ConsequentialError,
            step.IsFirstMeaningfulError, step.Deduction, step.MatchedKeyStepId, step.MatchedMethodId, step.StepName, step.Evidence, step.Confidence, step.VerifierType,
            MapErrors(step.Errors), step.TeacherVerified);
    }

    public static StepEvaluationDto FromBreakdown(PythonRubricBreakdownItem step) =>
        new(step.StepIndex, step.MatchedKeyStepId, step.Status, step.IsFirstMeaningfulError,
            step.ConsequentialError, step.Deduction, step.Feedback, null, null, null,
            step.AwardedScore, step.MaxScore, step.MatchedMethodId, step.StepName, step.Errors, step.TeacherVerified);

    public static decimal Score(decimal cap, decimal aiScore, IReadOnlyList<StepEvaluationDto>? steps)
    {
        if (steps is not { Count: > 0 }) return RoundWithin(Math.Clamp(aiScore, 0m, cap), cap);
        foreach (var step in steps) Map(step);
        return RoundWithin(EssayDeductionScoring.Calculate(cap, steps.Select(s => s.Deduction)), cap);
    }

    // Two decimals, halves rounded up, never above the question's own maximum.
    private static decimal RoundWithin(decimal value, decimal cap) =>
        Math.Min(Math.Round(value, 2, MidpointRounding.AwayFromZero), cap);

    private static IReadOnlyList<StepErrorResultDto>? MapErrors(IReadOnlyList<StepErrorDto>? errors)
    {
        if (errors is null) return null;
        if (errors.Count == 0) return [];
        return errors.Select(error => new StepErrorResultDto(
            error.ErrorId,
            error.ErrorCode,
            error.Category,
            error.Evidence,
            error.ExpectedCorrection,
            error.RootErrorId,
            error.Confidence,
            string.IsNullOrWhiteSpace(error.VerificationStatus) ? "AI_DETECTED" : error.VerificationStatus,
            error.TeacherNote)).ToList();
    }
}
