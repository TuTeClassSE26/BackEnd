using System.Text.Json;
using TuteClass.Application.Services.Assignments.Helpers;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class EssayRubricScoreNormalizerTests
{
    [Fact]
    public void AlignToQuestionScore_RescalesCheckpointPointsAndPreservesAnswer()
    {
        const string rubric = """
            {"finalAnswer":"x=2","methods":[{"checkpoints":[
              {"expectedOutcome":"Bước 1","maxScore":1},
              {"expectedOutcome":"Bước 2","maxScore":2}
            ]}]}
            """;

        using var result = JsonDocument.Parse(EssayRubricScoreNormalizer.AlignToQuestionScore(rubric, 2m)!);
        var root = result.RootElement;
        var steps = root.GetProperty("methods")[0].GetProperty("checkpoints");
        Assert.Equal("x=2", root.GetProperty("finalAnswer").GetString());
        Assert.Equal(2m, steps.EnumerateArray().Sum(step => step.GetProperty("maxScore").GetDecimal()));
        Assert.Equal(0.67m, steps[0].GetProperty("maxScore").GetDecimal());
        Assert.Equal(1.33m, steps[1].GetProperty("maxScore").GetDecimal());
    }

    [Fact]
    public void AlignToQuestionScore_AllocatesUnscoredCheckpoints()
    {
        const string rubric = """
            {"methods":[{"checkpoints":[{"maxScore":0},{"maxScore":0},{"maxScore":0}]}]}
            """;
        using var result = JsonDocument.Parse(EssayRubricScoreNormalizer.AlignToQuestionScore(rubric, 1m)!);
        var steps = result.RootElement.GetProperty("methods")[0].GetProperty("checkpoints");
        Assert.Equal(1m, steps.EnumerateArray().Sum(step => step.GetProperty("maxScore").GetDecimal()));
        Assert.Equal([0.5m, 0.25m, 0.25m], steps.EnumerateArray().Select(s => s.GetProperty("maxScore").GetDecimal()).ToArray());
    }

    [Theory]
    [InlineData(1.0, new[] { 1.0, 2.0, 1.0 }, new[] { 0.25, 0.50, 0.25 })]
    [InlineData(1.2, new[] { 1.0, 2.0, 1.0 }, new[] { 0.30, 0.60, 0.30 })]
    [InlineData(1.33, new[] { 1.0, 2.0, 1.0 }, new[] { 0.33, 0.67, 0.33 })]
    [InlineData(1.0, new[] { 2.0, 5.0, 3.0 }, new[] { 0.20, 0.50, 0.30 })]
    public void AllocateScores_HandlesCleanAndFractionalQuestionScores(double target, double[] weights, double[] expected)
    {
        var allocated = EssayRubricScoreNormalizer.AllocateScores(
            weights.Select(w => (decimal)w).ToArray(),
            (decimal)target);

        Assert.Equal(expected.Select(e => (decimal)e).ToArray(), allocated);
        Assert.Equal((decimal)target, allocated.Sum());
    }

    [Fact]
    public void AllocateScores_PreservesZeroWeightStepWhenOtherStepsArePositive()
    {
        var allocated = EssayRubricScoreNormalizer.AllocateScores([0m, 0.5m, 0.5m], 2m);
        Assert.Equal([0m, 1m, 1m], allocated);
    }
}
