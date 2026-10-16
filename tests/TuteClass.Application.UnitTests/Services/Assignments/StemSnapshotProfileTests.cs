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
