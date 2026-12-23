using System.Text.Json;
using System.Text.Json.Nodes;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments.Helpers;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class EssayRubricInputTests
{
    [Fact]
    public void ImportedRubric_ReconcilesScopeAndPreservesSolution()
    {
        var assignmentId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var payload = EssayRubricInput.Build("""
            {"assignmentId":"","questionId":"old-import-id","rubricId":"keep-id",
             "steps":[{"stepNumber":1,"description":"Mode","solutionKey":"6,5","maxScore":10}]}
            """, assignmentId, questionId);
        using var rubric = JsonDocument.Parse(payload.Rubric!);
        Assert.Equal(assignmentId.ToString(), rubric.RootElement.GetProperty("assignmentId").GetString());
        Assert.Equal(questionId.ToString(), rubric.RootElement.GetProperty("questionId").GetString());
        Assert.Equal("keep-id", rubric.RootElement.GetProperty("rubricId").GetString());
        using var reference = JsonDocument.Parse(JsonSerializer.Serialize(payload.ReferenceMethod));
        var checkpoint = reference.RootElement.GetProperty("checkpoints")[0];
        Assert.Equal("6,5", checkpoint.GetProperty("expected_outcome").GetString());
        Assert.Equal(10m, checkpoint.GetProperty("max_score").GetDecimal());
        Assert.True(checkpoint.GetProperty("is_mandatory").GetBoolean());
    }

    [Fact]
    public void NativeReference_PreservesCheckpointIdentity()
    {
        var payload = EssayRubricInput.Build("""
            {"QuestionId":"old","question_id":"old","checkpoints":[{"key_step_id":"cp-1","max_score":10}]}
            """, Guid.NewGuid(), Guid.NewGuid());
        using var reference = JsonDocument.Parse(JsonSerializer.Serialize(payload.ReferenceMethod));
        Assert.Equal("cp-1", reference.RootElement.GetProperty("checkpoints")[0].GetProperty("key_step_id").GetString());
        Assert.False(reference.RootElement.TryGetProperty("QuestionId", out _));
        Assert.False(reference.RootElement.TryGetProperty("question_id", out _));
    }

    [Theory]
    [InlineData("invalid")]
    [InlineData("{}")]
    [InlineData("[]")]
    public void InvalidStoredRubric_DoesNotSilentlyFallback(string json) =>
        Assert.Throws<ServiceUnavailableException>(() => EssayRubricInput.Build(json, Guid.NewGuid(), Guid.NewGuid()));

    [Fact]
    public void BlankRubricSkeleton_TreatedAsMissing()
    {
        var payload = EssayRubricInput.Build("""{"rubricId":"","steps":[],"methods":[]}""", Guid.NewGuid(), Guid.NewGuid());
        Assert.Null(payload.ReferenceMethod);
        Assert.Null(payload.Rubric);
    }

    [Fact]
    public void StepsOnlyInsideMethods_UsesThePrimaryMethod()
    {
        var payload = EssayRubricInput.Build(
            """{"steps":[],"methods":[{"isPrimary":false,"steps":[{"stepNumber":1,"description":"other","maxScore":1}]},{"isPrimary":true,"steps":[{"stepNumber":1,"description":"main","maxScore":2}]}]}""",
            Guid.NewGuid(), Guid.NewGuid());
        var checkpoint = Assert.Single(Assert.IsType<JsonArray>(((JsonObject)payload.ReferenceMethod!)["checkpoints"]));
        Assert.Equal("main", checkpoint!["name"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("""{"commonPitfalls":["Quên ĐKXĐ"],"steps":[{"stepNumber":1,"description":"a","maxScore":1}]}""")]
    [InlineData("""{"commonPitfalls":["Quên ĐKXĐ"],"steps":[],"methods":[{"isPrimary":true,"checkpoints":[{"step_order":1,"name":"a"}]}]}""")]
    [InlineData("""{"commonPitfalls":["Quên ĐKXĐ"],"checkpoints":[{"step_order":1,"name":"a"}]}""")]
    [InlineData("""{"common_pitfalls":["Quên ĐKXĐ"],"steps":[{"stepNumber":1,"description":"a","maxScore":1}]}""")]
    public void CommonPitfalls_ReachTheReferenceMethod(string json)
    {
        var payload = EssayRubricInput.Build(json, Guid.NewGuid(), Guid.NewGuid());
        using var reference = JsonDocument.Parse(JsonSerializer.Serialize(payload.ReferenceMethod));
        var root = reference.RootElement;
        var pitfalls = root.TryGetProperty("commonPitfalls", out var camel) ? camel : root.GetProperty("common_pitfalls");
        Assert.Equal("Quên ĐKXĐ", Assert.Single(pitfalls.EnumerateArray()).GetString());
    }

    [Fact]
    public void NoCommonPitfalls_ReferenceHasNoPitfallsField()
    {
        var payload = EssayRubricInput.Build(
            """{"gradingNotes":["cũ"],"steps":[{"stepNumber":1,"description":"a","maxScore":1}]}""", Guid.NewGuid(), Guid.NewGuid());
        var reference = (JsonObject)payload.ReferenceMethod!;
        Assert.False(reference.ContainsKey("commonPitfalls"));
        Assert.False(reference.ContainsKey("gradingNotes"));
    }

    [Fact]
    public void OptionalStepFlag_ReachesTheReferenceMethod()
    {
        var payload = EssayRubricInput.Build(
            """{"steps":[{"stepNumber":1,"description":"a","maxScore":1,"isMandatory":false},{"stepNumber":2,"description":"b","maxScore":1}]}""",
            Guid.NewGuid(), Guid.NewGuid());
        var checkpoints = Assert.IsType<JsonArray>(((JsonObject)payload.ReferenceMethod!)["checkpoints"]);
        Assert.False(checkpoints[0]!["is_mandatory"]!.GetValue<bool>());
        Assert.True(checkpoints[1]!["is_mandatory"]!.GetValue<bool>());
    }

    [Fact]
    public void MissingRubric_AllowsAiFallback()
    {
        var payload = EssayRubricInput.Build(null, Guid.NewGuid(), Guid.NewGuid());
        Assert.Null(payload.ReferenceMethod);
        Assert.Null(payload.Rubric);
    }

    [Fact]
    public void OtherMethods_ReachTheGraderAsAlternatives()
    {
        var payload = EssayRubricInput.Build("""
            {"steps":[{"stepNumber":1,"description":"Giải nghiệm","solutionKey":"x=2; x=3","maxScore":2}],
             "methods":[
               {"methodId":"M01","methodName":"Giải nghiệm","isPrimary":true,
                "steps":[{"stepNumber":1,"description":"Giải nghiệm","solutionKey":"x=2; x=3","maxScore":2}]},
               {"methodId":"M02","methodName":"Vi-ét","isPrimary":false,
                "steps":[{"stepNumber":1,"description":"Điều kiện","solutionKey":"Δ>0","maxScore":0.5},
                         {"stepNumber":2,"description":"Vi-ét","solutionKey":"5","maxScore":1.5,"isMandatory":false}]},
               {"methodName":"Trống","isPrimary":false,"steps":[]}]}
            """, Guid.NewGuid(), Guid.NewGuid());
        using var reference = JsonDocument.Parse(JsonSerializer.Serialize(payload.ReferenceMethod));
        var root = reference.RootElement;
        Assert.Equal("M01", root.GetProperty("method_id").GetString());
        var alternatives = root.GetProperty("alternative_methods");
        Assert.Equal(1, alternatives.GetArrayLength());
        var alternative = alternatives[0];
        Assert.Equal("M02", alternative.GetProperty("method_id").GetString());
        Assert.Equal("Vi-ét", alternative.GetProperty("method_name").GetString());
        var checkpoints = alternative.GetProperty("checkpoints");
        Assert.Equal(2, checkpoints.GetArrayLength());
        Assert.Equal("5", checkpoints[1].GetProperty("expected_outcome").GetString());
        Assert.Equal(1.5m, checkpoints[1].GetProperty("max_score").GetDecimal());
        Assert.False(checkpoints[1].GetProperty("is_mandatory").GetBoolean());
    }

    [Fact]
    public void AlternativeWithClashingId_GetsAUniqueId()
    {
        var payload = EssayRubricInput.Build("""
            {"methods":[
               {"methodId":"M01","isPrimary":true,"steps":[{"stepNumber":1,"description":"a","maxScore":1}]},
               {"methodId":"M01","isPrimary":false,"steps":[{"stepNumber":1,"description":"b","maxScore":1}]}]}
            """, Guid.NewGuid(), Guid.NewGuid());
        using var reference = JsonDocument.Parse(JsonSerializer.Serialize(payload.ReferenceMethod));
        Assert.Equal("M01", reference.RootElement.GetProperty("method_id").GetString());
        Assert.Equal("M02", reference.RootElement.GetProperty("alternative_methods")[0].GetProperty("method_id").GetString());
    }

    [Fact]
    public void SingleMethod_SendsNoAlternatives()
    {
        var payload = EssayRubricInput.Build("""
            {"steps":[{"stepNumber":1,"description":"a","maxScore":1}],
             "methods":[{"methodId":"M01","isPrimary":true,"steps":[{"stepNumber":1,"description":"a","maxScore":1}]}]}
            """, Guid.NewGuid(), Guid.NewGuid());
        using var reference = JsonDocument.Parse(JsonSerializer.Serialize(payload.ReferenceMethod));
        Assert.False(reference.RootElement.TryGetProperty("alternative_methods", out _));
    }
}
