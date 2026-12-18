using System.Text.Json;
using TuteClass.Application.Services.Assignments.Helpers;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class AssignmentGenerationResultMapperTests
{
    [Fact]
    public void ToExamImportResult_MapsMcqTrueFalseAndEssay()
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
              "stem": "Xét các mệnh đề",
              "difficulty": "easy",
              "score": 1,
              "verificationStatus": "passed",
              "statements": [
                { "id": "a", "content": "Tổng bằng 5", "isCorrect": true },
                { "id": "b", "content": "Tích bằng -6", "isCorrect": false }
              ]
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
              "finalAnswer": "a) x=1\\n\\nb) Sai key ngắn",
              "commonPitfalls": ["sai dấu"],
              "solutionMethod": {
                "methodId": "M01",
                "methodName": "Cách chính",
                "isPrimary": true,
                "checkpoints": [
                  {
                    "stepOrder": 1,
                    "name": "Đặt phương trình",
                    "expectedOutcome": "Đưa về $(x-1)(x-2)=0$.",
                    "criteria": "",
                    "maxScore": 1,
                    "isMandatory": true
                  },
                  {
                    "stepOrder": 2,
                    "name": "Kết luận",
                    "expectedOutcome": "Nghiệm $x=1$ hoặc $x=2$.",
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

        Assert.Equal(3, result.Questions!.Count);
        Assert.Equal("MCQ", result.Questions[0].QuestionType);
        Assert.Equal("1 + 1 = ?", result.Questions[0].Stem);
        Assert.Equal(4, result.Questions[0].Choices!.Count);
        Assert.Contains(result.Questions[0].Choices!, choice => choice is { Label: "B", IsCorrect: true });
        Assert.Equal("TRUE_FALSE", result.Questions[1].QuestionType);
        Assert.Equal("Xét các mệnh đề", result.Questions[1].Stem);
        Assert.Equal(2, result.Questions[1].Choices!.Count);
        Assert.Contains(result.Questions[1].Choices!, choice => choice is { Label: "a", IsCorrect: true });
        Assert.Contains(result.Questions[1].Choices!, choice => choice is { Label: "b", IsCorrect: false });
        Assert.Equal("ESSAY", result.Questions[2].QuestionType);
        Assert.False(string.IsNullOrWhiteSpace(result.Questions[2].Rubric));
        Assert.Null(result.Questions[0].Rubric);
        Assert.Contains("Đưa về $(x-1)(x-2)=0$.", result.Questions[2].Explanation);
        Assert.Contains("Nghiệm $x=1$ hoặc $x=2$.", result.Questions[2].Explanation);
        Assert.DoesNotContain("\\n\\n", result.Questions[2].Explanation);
        using var rubricDoc = JsonDocument.Parse(result.Questions[2].Rubric!);
        Assert.Equal(
            "a) x=1\n\nb) Sai key ngắn",
            rubricDoc.RootElement.GetProperty("finalAnswer").GetString());
        Assert.Empty(result.Questions[0].ReviewIssues!);
        Assert.Empty(result.Questions[2].ReviewIssues!);
    }

    [Fact]
    public void ToExamImportResult_KeepsAlternativeMethodsInTheRubric()
    {
        var essay = JsonDocument.Parse("""
            {
              "sequence": 1, "questionType": "essay", "stem": "Tính $x_1 + x_2$", "score": 2,
              "verificationStatus": "passed", "finalAnswer": "$5$",
              "solutionMethod": {"methodId": "M01", "methodName": "Giải nghiệm", "isPrimary": true,
                "checkpoints": [{"stepOrder": 1, "name": "Tổng", "expectedOutcome": "$5$", "maxScore": 2}]},
              "alternativeMethods": [{"methodId": "M02", "methodName": "Vi-ét", "isPrimary": false,
                "checkpoints": [{"stepOrder": 1, "name": "Vi-ét", "expectedOutcome": "$5$", "maxScore": 2}]}]
            }
            """).RootElement.Clone();

        var result = AssignmentGenerationResultMapper.ToExamImportResult("Đề AI", [essay]);

        using var rubric = JsonDocument.Parse(result.Questions![0].Rubric!);
        var methods = rubric.RootElement.GetProperty("methods");
        Assert.Equal(2, methods.GetArrayLength());
        Assert.Equal("M01", methods[0].GetProperty("methodId").GetString());
        Assert.Equal("Vi-ét", methods[1].GetProperty("methodName").GetString());
        // The explanation shown to the teacher stays the primary method's solution.
        Assert.DoesNotContain("Vi-ét", result.Questions[0].Explanation);

        Assert.False(rubric.RootElement.TryGetProperty("reviewWarnings", out _));

        var reference = EssayRubricInput.Build(result.Questions[0].Rubric, Guid.NewGuid(), Guid.NewGuid());
        using var referenceDoc = JsonDocument.Parse(JsonSerializer.Serialize(reference.ReferenceMethod));
        Assert.Equal("M02", referenceDoc.RootElement.GetProperty("alternative_methods")[0].GetProperty("method_id").GetString());
    }

    [Fact]
    public void ToExamImportResult_KeepsRubricReviewWarningsForTheEditor()
    {
        var essay = JsonDocument.Parse("""
            {
              "sequence": 1, "questionType": "essay", "stem": "Tính $|\\vec{u}|$", "score": 1,
              "verificationStatus": "passed", "finalAnswer": "$5$",
              "reviewWarnings": ["Sai số học trong độ dài vectơ", " "],
              "solutionMethod": {"methodId": "M01", "isPrimary": true,
                "checkpoints": [{"stepOrder": 1, "name": "Độ dài", "expectedOutcome": "$5$", "maxScore": 1}]}
            }
            """).RootElement.Clone();

        var result = AssignmentGenerationResultMapper.ToExamImportResult("Đề AI", [essay]);

        using var rubric = JsonDocument.Parse(result.Questions![0].Rubric!);
        var warnings = rubric.RootElement.GetProperty("reviewWarnings");
        Assert.Equal(1, warnings.GetArrayLength());
        Assert.Equal("Sai số học trong độ dài vectơ", warnings[0].GetString());
    }

    [Fact]
    public void ToExamImportResult_MapsRejectReasons_ToReviewIssues()
    {
        var questions = new[]
        {
            JsonDocument.Parse("""
            {
              "sequence": 1,
              "questionType": "mcq",
              "stem": "Chọn mô tả đúng?",
              "difficulty": "easy",
              "score": 1,
              "verificationStatus": "needs_review",
              "rejectReasons": ["llm_verifier_conflict", "no compatible checker"],
              "choices": [
                { "label": "A", "content": "1" },
                { "label": "B", "content": "2" },
                { "label": "C", "content": "3" },
                { "label": "D", "content": "4" }
              ],
              "correctLabels": ["B"],
              "modelAnswer": "A"
            }
            """).RootElement.Clone()
        };

        var result = AssignmentGenerationResultMapper.ToExamImportResult("Đề AI", questions);

        Assert.Single(result.Questions!);
        // Verifier conflicts are resolved by taking the verifier key, so they are not a teacher warning.
        var issue = Assert.Single(result.Questions[0].ReviewIssues!);
        Assert.Equal("noCompatibleChecker", issue.Code);
        Assert.All(result.Questions[0].ReviewIssues!, issue => Assert.Equal("warning", issue.Severity));
    }

    [Fact]
    public void ToExamImportResult_MapsP0InvariantRejectReasons()
    {
        var questions = new[]
        {
            JsonDocument.Parse("""
            {
              "sequence": 1,
              "questionType": "essay",
              "stem": "Tìm giao điểm A.",
              "difficulty": "easy",
              "score": 1,
              "verificationStatus": "needs_review",
              "rejectReasons": ["essay_stem_invalid", "multiple_valid_choices", "missing_correct_choice"],
              "finalAnswer": "A(1;2)"
            }
            """).RootElement.Clone()
        };

        var result = AssignmentGenerationResultMapper.ToExamImportResult("Đề AI", questions);

        Assert.Single(result.Questions!);
        Assert.Equal(3, result.Questions[0].ReviewIssues!.Count);
        Assert.Contains(result.Questions[0].ReviewIssues!, issue =>
            issue.Code == "essayStemInvalid"
            && issue.Message.Contains("không tồn tại", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.Questions[0].ReviewIssues!, issue => issue.Code == "multipleValidChoices");
        Assert.Contains(result.Questions[0].ReviewIssues!, issue => issue.Code == "missingCorrectChoice");
    }

    [Fact]
    public void ToExamImportResult_ConflictModelAnswer_UsesOnlyVerifiedCorrectLabels()
    {
        var questions = new[]
        {
            JsonDocument.Parse("""
            {
              "sequence": 1,
              "questionType": "mcq",
              "stem": "Cho phương trình đường thẳng d: 4x - 2y + 5 = 0.",
              "difficulty": "easy",
              "score": 2.5,
              "verificationStatus": "needs_review",
              "rejectReasons": ["llm_verifier_conflict"],
              "choices": [
                { "label": "A", "content": "4x - 2y - 7 = 0" },
                { "label": "B", "content": "4x - 2y + 1 = 0" },
                { "label": "C", "content": "4x + 2y - 8 = 0" },
                { "label": "D", "content": "4x + 2y - 14 = 0" }
              ],
              "correctLabels": ["A"],
              "modelAnswer": "B"
            }
            """).RootElement.Clone()
        };

        var result = AssignmentGenerationResultMapper.ToExamImportResult("Đề AI", questions);

        Assert.Single(result.Questions!);
        var mcq = result.Questions[0];
        Assert.Equal("A", mcq.Answer);
        Assert.NotNull(mcq.Answers);
        Assert.Equal(new[] { "A" }, mcq.Answers);
        Assert.Single(mcq.Choices!, choice => choice.IsCorrect);
        Assert.Contains(mcq.Choices!, choice => choice is { Label: "A", IsCorrect: true });
        Assert.DoesNotContain(mcq.Choices!, choice => choice is { Label: "B", IsCorrect: true });
        Assert.Empty(mcq.ReviewIssues!);
    }

    [Fact]
    public void ToExamImportResult_KeepsLatexCommandsWhenSplittingLiteralNewlines()
    {
        var questions = new[]
        {
            JsonDocument.Parse("""
            {
              "sequence": 1,
              "questionType": "essay",
              "stem": "Tính độ dài và phương.",
              "difficulty": "hard",
              "score": 1,
              "verificationStatus": "passed",
              "finalAnswer": "$\\left(3\\sqrt{3}\\right)$\\n$x \\neq 1$, $\\nabla f$, $\\rightarrow$"
            }
            """).RootElement.Clone()
        };

        var result = AssignmentGenerationResultMapper.ToExamImportResult("Đề AI", questions);
        var answer = result.Questions![0].Explanation;

        Assert.Contains("\\right", answer);
        Assert.Contains("\\neq", answer);
        Assert.Contains("\\nabla", answer);
        Assert.Contains("\\rightarrow", answer);
        Assert.Contains("\n", answer);
        Assert.DoesNotContain("\night", answer);
    }

    [Fact]
    public void ToExamImportResult_KeepsNotEqualButStillSplitsItemE()
    {
        var questions = new[]
        {
            JsonDocument.Parse("""
            {
              "sequence": 1,
              "questionType": "essay",
              "stem": "Giải phương trình.",
              "difficulty": "hard",
              "score": 1,
              "verificationStatus": "passed",
              "finalAnswer": "d) $b+1 \\ne a-2$\\ne) $x=1$"
            }
            """).RootElement.Clone()
        };

        var result = AssignmentGenerationResultMapper.ToExamImportResult("Đề AI", questions);

        Assert.Equal("d) $b+1 \\ne a-2$\ne) $x=1$", result.Questions![0].Explanation);
    }

    [Theory]
    [InlineData("passed", 0)]
    [InlineData("needs_review", 1)]
    public void ToExamImportResult_NeverTellsTeacherThatTheFigureWasNotDrawn(string status, int issueCount)
    {
        var questions = new[]
        {
            JsonDocument.Parse($$"""
            {
              "sequence": 1,
              "questionType": "essay",
              "stem": "Tính độ dài AB.",
              "difficulty": "easy",
              "score": 1,
              "verificationStatus": "{{status}}",
              "rejectReasons": ["figure_not_drawn"],
              "finalAnswer": "AB = 4"
            }
            """).RootElement.Clone()
        };

        var result = AssignmentGenerationResultMapper.ToExamImportResult("Đề AI", questions);

        var issues = result.Questions![0].ReviewIssues!;
        Assert.Equal(issueCount, issues.Count);
        Assert.DoesNotContain(issues, issue => issue.Code == "figureNotDrawn");
    }
}
