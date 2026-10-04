using System.Text.Json;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models.AiContracts;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public class EssayStepMappingTests
{
    [Fact]
    public void LegacyStep_DoesNotInventAllocation()
    {
        var result = EssayStepMapping.Map(new(17, null, "failed", false, true, 0m, null, null, null, null));
        Assert.Null(result.StepName);
        Assert.Equal(string.Empty, result.Description);
        Assert.Null(result.MaxScore);
        Assert.Null(result.AwardedScore);
        Assert.Equal(0m, result.Deduction);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Transport_PreservesNameDistinctFromFeedback(bool breakdown)
    {
        var dto = breakdown
            ? EssayStepMapping.FromBreakdown(JsonSerializer.Deserialize<PythonRubricBreakdownItem>(
                "{\"step_index\":7,\"status\":\"passed\",\"deduction\":0,\"step_name\":\"Apply formula\",\"feedback\":\"Correct\"}")!)
            : JsonSerializer.Deserialize<StepEvaluationDto>(
                "{\"stepIndex\":7,\"status\":\"passed\",\"deduction\":0,\"stepName\":\"Apply formula\",\"feedback\":\"Correct\"}")!;
        var mapped = EssayStepMapping.Map(dto);
        Assert.Equal("Apply formula", mapped.StepName);
        Assert.Equal("Apply formula", mapped.Description);
        Assert.Equal("Correct", mapped.Feedback);
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(mapped,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
        Assert.Equal("Apply formula", json.RootElement.GetProperty("stepName").GetString());
    }

    [Theory]
    [InlineData(null, 5.0)]
    [InlineData(2.0, null)]
    [InlineData(-1.0, 5.0)]
    [InlineData(6.0, 5.0)]
    public void InvalidAllocation_IsRejected(double? awarded, double? cap)
    {
        Assert.Throws<BadRequestException>(() => EssayStepMapping.Map(new(1, null, "passed", false, false,
            0m, null, null, null, null, (decimal?)awarded, (decimal?)cap)));
    }

    [Fact]
    public void EmptyAllocation_PreservesTotalOnlyScore()
    {
        Assert.Equal(6m, EssayStepMapping.Score(10m, 6m, []));
        Assert.Equal(10m, EssayStepMapping.Score(10m, 100m, []));
    }
}

