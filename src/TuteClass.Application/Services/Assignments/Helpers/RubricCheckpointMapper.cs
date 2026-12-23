using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Application.Services.EssayGrading.Models;

namespace TuteClass.Application.Services.Assignments.Helpers;

/// <summary>
/// Turns AI rubric checkpoints into rubric steps worth exactly <c>maxScore</c> in total.
/// Shared by single rubric generation and the batch completion event so both score steps the same way.
/// </summary>
public static class RubricCheckpointMapper
{
    public static List<RubricStepDto> ToSteps(
        IReadOnlyList<SemanticCheckpointAiDto> checkpoints,
        decimal maxScore)
    {
        var generatedSteps = new List<RubricStepDto>();
        if (checkpoints == null || checkpoints.Count == 0) return generatedSteps;

        var roundedAiScores = checkpoints.All(c => c.MaxScore.HasValue && c.MaxScore.Value > 0)
            ? checkpoints.Select(c => Math.Round(c.MaxScore!.Value, 2, MidpointRounding.AwayFromZero)).ToArray()
            : null;
        bool aiCalculatedScores = roundedAiScores is not null
            && roundedAiScores.All(s => s > 0)
            && roundedAiScores.Sum() == maxScore;

        decimal[] stepScores;
        if (aiCalculatedScores)
        {
            stepScores = roundedAiScores!;
        }
        else
        {
            var weights = checkpoints
                .Select(c => (c.RelativeWeight.HasValue && c.RelativeWeight.Value > 0)
                    ? c.RelativeWeight.Value
                    : (c.MaxScore.HasValue && c.MaxScore.Value > 0 ? c.MaxScore.Value : 1.0m))
                .ToArray();
            stepScores = EssayRubricScoreNormalizer.AllocateScores(weights, maxScore);
        }

        for (int i = 0; i < checkpoints.Count; i++)
        {
            var c = checkpoints[i];
            var stepName = !string.IsNullOrWhiteSpace(c.Name) ? c.Name : (!string.IsNullOrWhiteSpace(c.Description) ? c.Description : $"Bước {c.StepOrder}");
            var solution = !string.IsNullOrWhiteSpace(c.ExpectedOutcome) ? c.ExpectedOutcome : c.SolutionKey;

            generatedSteps.Add(new RubricStepDto(
                StepNumber: c.StepOrder > 0 ? c.StepOrder : i + 1,
                Description: stepName,
                MaxScore: stepScores[i],
                SolutionKey: solution,
                Criteria: string.IsNullOrWhiteSpace(c.Criteria) ? null : c.Criteria,
                IsMandatory: c.IsMandatory));
        }

        return generatedSteps;
    }
}
