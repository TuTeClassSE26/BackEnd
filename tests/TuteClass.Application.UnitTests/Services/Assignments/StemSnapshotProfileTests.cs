using System.Text.Json;
using FluentAssertions;
using TuteClass.Application.Services.Assignments.Helpers;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class StemSnapshotProfileTests
{
    [Fact]
    public void MaterialReferenceAndStatusChangesAffectHash_OrderAndScoreAreExcluded()
    {
        var raw = JsonDocument.Parse("""
        {"sequence":1,"questionType":"mcq","stem":"Đề","choices":[{"label":"A","content":"1"},{"label":"B","content":"2"}],
         "correctLabels":["A"],"solution":"1","verificationStatus":"passed","rejectReasons":[],"score":1}
        """).RootElement;
        var job = Guid.NewGuid(); var question = Guid.NewGuid();
        var hash = StemSnapshotProfile.Build(job, question, 1, raw).GetProperty("snapshotHash").GetString();
        var node = System.Text.Json.Nodes.JsonNode.Parse(raw.GetRawText())!;
        node["score"] = 9; node["orderIndex"] = 5;
        StemSnapshotProfile.Build(job, question, 1, JsonSerializer.SerializeToElement(node)).GetProperty("snapshotHash").GetString().Should().Be(hash);
        node["solution"] = "Tham chiếu mới";
        StemSnapshotProfile.Build(job, question, 1, JsonSerializer.SerializeToElement(node)).GetProperty("snapshotHash").GetString().Should().NotBe(hash);
        node["solution"] = "1"; node["verificationStatus"] = "needs_review";
        StemSnapshotProfile.Build(job, question, 1, JsonSerializer.SerializeToElement(node)).GetProperty("snapshotHash").GetString().Should().NotBe(hash);
    }

    private const string FigureQuestion = """
        {"sequence":1,"questionType":"mcq","stem":"Cho parabol (P) như hình bên. Tìm đỉnh.",
         "choices":[{"label":"A","content":"(2; -1)"},{"label":"B","content":"(1; 0)"}],
         "correctLabels":["A"],"solution":"(2; -1)","verificationStatus":"passed","rejectReasons":[],
         "visualRole":"data","figureSource":"Cho parabol (P): y = x^2 - 4x + 3."}
        """;

    [Fact]
    public void FigureSourceIsPartOfTheSnapshotAndItsHash()
    {
        var raw = JsonDocument.Parse(FigureQuestion).RootElement;
        var job = Guid.NewGuid(); var question = Guid.NewGuid();
        var snapshot = StemSnapshotProfile.Build(job, question, 1, raw);
        snapshot.GetProperty("figureSource").GetString().Should().Be("Cho parabol (P): y = x^2 - 4x + 3.");
        snapshot.GetProperty("visualRole").GetString().Should().Be("data");

        var node = System.Text.Json.Nodes.JsonNode.Parse(raw.GetRawText())!;
        node["figureSource"] = "Cho parabol (P): y = x^2 - 2x.";
        StemSnapshotProfile.Build(job, question, 1, JsonSerializer.SerializeToElement(node)).GetProperty("snapshotHash").GetString()
            .Should().NotBe(snapshot.GetProperty("snapshotHash").GetString());
    }

    [Fact]
    public void TextQuestionSnapshotKeepsItsShape()
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(FigureQuestion)!.AsObject();
        node["visualRole"] = "none"; node["figureSource"] = null;
        var withKeys = StemSnapshotProfile.Build(Guid.Empty, Guid.Empty, 1, JsonSerializer.SerializeToElement(node));
        node.Remove("visualRole"); node.Remove("figureSource");
        var withoutKeys = StemSnapshotProfile.Build(Guid.Empty, Guid.Empty, 1, JsonSerializer.SerializeToElement(node));

        withKeys.TryGetProperty("figureSource", out _).Should().BeFalse();
        withKeys.GetProperty("snapshotHash").GetString().Should().Be(withoutKeys.GetProperty("snapshotHash").GetString());
    }

    [Theory]
    [InlineData("\"figureSource\":\"Cho parabol (P): y = x^2 - 4x + 3.\"", "\"figureSource\":\" \"")]
    [InlineData("\"visualRole\":\"data\"", "\"visualRole\":\"decor\"")]
    public void InvalidFigureFieldsRejected(string original, string replacement)
    {
        using var doc = JsonDocument.Parse(FigureQuestion.Replace(original, replacement));
        Assert.Throws<ExamImportEventContractException>(() => StemSnapshotProfile.ValidateQuestions([doc.RootElement]));
    }

    [Fact]
    public void ValidFigureQuestionAccepted()
    {
        using var doc = JsonDocument.Parse(FigureQuestion);
        StemSnapshotProfile.ValidateQuestions([doc.RootElement]);
    }

    [Theory]
    [InlineData("{\"a\":1,\"a\":2}")]
    [InlineData("9007199254740992")]
    [InlineData("0.00000000000000000000000000001")]
    [InlineData("1.12345678901234567890123456789")]
    public void InvalidCanonicalValuesRejected(string raw)
    {
        using var doc = JsonDocument.Parse(raw);
        Assert.Throws<ExamImportEventContractException>(() => StemSnapshotProfile.CanonicalBytes(doc.RootElement));
    }
}
