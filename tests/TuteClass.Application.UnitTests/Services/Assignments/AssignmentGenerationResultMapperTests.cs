using System.Text.Json;
using TuteClass.Application.Services.Assignments.Helpers;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class AssignmentGenerationResultMapperTests
{
    [Fact]
    public void ToExamImportResult_MapsMcqAndEssay_SkipsTrueFalse()
    {
        var questions = new[]
        {
            JsonDocument.Parse("""
            {
              "sequence": 1,
              "questionType": "mcq",
              "stem": "1 + 1 = ?",
              "difficulty": "easy",
              "score": 1,
              "verificationStatus": "passed",
              "choices": [
                { "label": "A", "content": "1" },
                { "label": "B", "content": "2" },
                { "label": "C", "content": "3" },
                { "label": "D", "content": "4" }
              ],
              "correctLabels": ["B"],
              "modelAnswer": "B",
              "solution": "1+1=2"
            }
            """).RootElement.Clone(),
            JsonDocument.Parse("""
            {
              "sequence": 2,
              "questionType": "true_false",
              "stem": "Skip me",
              "difficulty": "easy",
              "score": 1,
              "verificationStatus": "passed",
              "statements": [{ "id": "s1", "content": "x", "isCorrect": true }]
            }
            """).RootElement.Clone(),
            JsonDocument.Parse("""
            {
              "sequence": 3,
              "questionType": "essay",
              "stem": "Giải phương trình",
              "difficulty": "medium",
              "score": 2,
              "verificationStatus": "passed",
              "finalAnswer": "x=1",
              "commonPitfalls": ["sai dấu"],
              "solutionMethod": {
                "methodId": "M01",
                "methodName": "Cách chính",
                "isPrimary": true,
                "checkpoints": [
                  {
                    "stepOrder": 1,
                    "name": "Bước 1",
                    "expectedOutcome": "x=1",
                    "criteria": "",
                    "maxScore": 1,
                    "isMandatory": true
                  }
                ]
              }
            }
            """).RootElement.Clone()
        };

        var result = AssignmentGenerationResultMapper.ToExamImportResult("Đề AI", questions);

        Assert.Equal(2, result.Questions!.Count);
        Assert.Equal("MCQ", result.Questions[0].QuestionType);
        Assert.Equal("1 + 1 = ?", result.Questions[0].Stem);
        Assert.Equal(4, result.Questions[0].Choices!.Count);
        Assert.Contains(result.Questions[0].Choices!, choice => choice is { Label: "B", IsCorrect: true });
        Assert.Equal("ESSAY", result.Questions[1].QuestionType);
        Assert.False(string.IsNullOrWhiteSpace(result.Questions[1].Rubric));
        Assert.Null(result.Questions[0].Rubric);
    }
}
