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

    [Fact]
    public void MissingRubric_AllowsAiFallback()
    {
        var payload = EssayRubricInput.Build(null, Guid.NewGuid(), Guid.NewGuid());
        Assert.Null(payload.ReferenceMethod);
        Assert.Null(payload.Rubric);
    }
}
