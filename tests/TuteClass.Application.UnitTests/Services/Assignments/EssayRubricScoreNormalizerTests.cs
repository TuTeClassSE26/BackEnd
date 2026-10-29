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
    }
}
