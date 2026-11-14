using System.Text.Json;
using FluentAssertions;
using TuteClass.Application.Services.LearningPaths.Models;
using Xunit;

namespace TuteClass.Application.UnitTests.Services.LearningPaths;

/// <summary>
/// Wire contract with AI-Services (app/schemas/learning_paths.py). Requests must be camelCase with the field names
/// Pydantic expects; responses are exactly what FastAPI returns (camelCase, by_alias).
/// </summary>
public sealed class LearningPathAiContractTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web) { PropertyNameCaseInsensitive = true };

    [Fact]
    public void Content_request_uses_python_field_names()
    {
        var request = new LearningPathAiRequest("Toán", "10", "WEAK", "AUTO",
            [new LearningPathAiStage("s1", "Bài", "Chương", "REMEDIATE", 40m, 4, [new LearningPathAiKnowledge(Guid.NewGuid(), "KT", "YC")])],
            [new LearningPathAiSession("x1", "s1", 1, ["FLASHCARD"])]);

        using var json = JsonDocument.Parse(JsonSerializer.Serialize(request, Web));
        var root = json.RootElement;
        root.GetProperty("gradeLevel").GetString().Should().Be("10");
        root.GetProperty("learnerTier").GetString().Should().Be("WEAK");
        var stage = root.GetProperty("stages")[0];
        stage.GetProperty("stageKey").GetString().Should().Be("s1");
        stage.GetProperty("flashcardCount").GetInt32().Should().Be(4);
        stage.GetProperty("baselinePercent").GetDecimal().Should().Be(40m);
        stage.GetProperty("knowledge")[0].TryGetProperty("nodeId", out _).Should().BeTrue();
        root.GetProperty("sessions")[0].GetProperty("activityKinds")[0].GetString().Should().Be("FLASHCARD");
    }

    [Fact]
    public void Question_request_sends_level_name_and_integer_grade()
    {
        var request = new LearningPathAiQuestionRequest("Toán", 10,
            [new LearningPathAiQuestionSlot("a:Apply", "Bài", null, "Apply", [new LearningPathAiQuestionTarget(Guid.NewGuid(), "KT", null)])]);

        using var json = JsonDocument.Parse(JsonSerializer.Serialize(request, Web));
        json.RootElement.GetProperty("grade").GetInt32().Should().Be(10);
        var slot = json.RootElement.GetProperty("slots")[0];
        slot.GetProperty("slotKey").GetString().Should().Be("a:Apply");
        slot.GetProperty("level").GetString().Should().Be("Apply", "Pydantic CognitiveLevelName expects Recognize/Understand/Apply");
        slot.GetProperty("targets")[0].TryGetProperty("knowledgeNodeId", out _).Should().BeTrue();
    }

    [Fact]
    public void Responses_from_fastapi_deserialize()
    {
        var node = Guid.NewGuid();
        var content = JsonSerializer.Deserialize<LearningPathAiResponse>($$"""
            {"rationale":"r","stages":[{"stageKey":"s1","flashcards":[{"knowledgeNodeId":"{{node}}","front":"f","back":"b",
              "example":null,"commonMistake":"m","hint":null}]}],"sessions":[{"sessionKey":"x1","title":"t","goal":null}]}
            """, Web)!;
        content.Stages[0].Flashcards[0].KnowledgeNodeId.Should().Be(node);
        content.Stages[0].Flashcards[0].CommonMistake.Should().Be("m");
        content.Sessions[0].Title.Should().Be("t");

        var hints = JsonSerializer.Deserialize<LearningPathAiHintResponse>(
            """{"items":[{"questionKey":"q1","hints":["h1","h2"]}]}""", Web)!;
        hints.Items[0].Hints.Should().Equal("h1", "h2");

        var questions = JsonSerializer.Deserialize<LearningPathAiQuestionResponse>($$"""
            {"slots":[{"slotKey":"a:Apply","questions":[{"knowledgeNodeId":"{{node}}","stem":"s",
              "choices":[{"label":"A","content":"1"},{"label":"B","content":"2"}],"correctLabels":["B"],"solution":null}]}]}
            """, Web)!;
        questions.Slots[0].Questions[0].CorrectLabels.Should().Equal("B");
        questions.Slots[0].Questions[0].Choices.Should().HaveCount(2);
    }
}
