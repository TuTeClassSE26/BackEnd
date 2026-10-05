using System.Globalization;
using System.Text.Json;
using TuteClass.Application.Services.Assignments.Models;

namespace TuteClass.Application.Services.Assignments.Helpers;

public static class AssignmentGenerationResultMapper
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static ExamImportParsedResult ToExamImportResult(
        string examName,
        IReadOnlyList<JsonElement> questions)
    {
        var mapped = new List<ExamImportParsedQuestion>();
        var orderIndex = 0;

        foreach (var question in questions)
        {
            if (question.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var questionType = ReadString(question, "questionType", "question_type")?.Trim().ToLowerInvariant();
            if (questionType is "true_false" or "truefalse")
            {
                continue;
            }

            orderIndex++;
            if (questionType is "mcq")
            {
                mapped.Add(MapMcq(question, orderIndex));
                continue;
            }

            if (questionType is "essay")
            {
                mapped.Add(MapEssay(question, orderIndex));
                continue;
            }

            // Unknown types are skipped so publish is not blocked.
            orderIndex--;
        }

        return new ExamImportParsedResult(
            ExamName: examName,
            Subject: null,
            Grade: null,
            DurationMinutes: null,
            TotalScore: mapped.Sum(q => q.Score ?? 0m),
            Questions: mapped,
            ReviewIssues: []);
    }

    private static ExamImportParsedQuestion MapMcq(JsonElement question, int orderIndex)
    {
        var stem = ReadString(question, "stem") ?? string.Empty;
        var score = ReadDecimal(question, "score") ?? 1m;
        var explanation = ReadString(question, "solution");
        var correctLabels = ReadStringArray(question, "correctLabels", "correct_labels")
            .Select(label => label.Trim().ToUpperInvariant())
            .Where(label => label.Length > 0)
            .ToHashSet(StringComparer.Ordinal);
        var modelAnswer = ReadString(question, "modelAnswer", "model_answer")?.Trim().ToUpperInvariant();
        if (correctLabels.Count == 0 && !string.IsNullOrWhiteSpace(modelAnswer))
        {
            correctLabels.Add(modelAnswer);
        }

        var choices = new List<ExamImportParsedChoice>();
        if (question.TryGetProperty("choices", out var choicesElement)
            && choicesElement.ValueKind == JsonValueKind.Array)
        {
            var choiceIndex = 0;
            foreach (var choice in choicesElement.EnumerateArray())
            {
                choiceIndex++;
                var label = ReadString(choice, "label")?.Trim().ToUpperInvariant() ?? ((char)('A' + choiceIndex - 1)).ToString();
                var content = ReadString(choice, "content") ?? string.Empty;
                choices.Add(new ExamImportParsedChoice(
                    OptionId: Guid.NewGuid(),
                    Content: content,
                    IsCorrect: correctLabels.Contains(label),
                    OrderIndex: choiceIndex,
                    Label: label));
            }
        }

        if (choices.Count >= 2 && choices.All(choice => !choice.IsCorrect))
        {
            choices = choices
                .Select((choice, index) => choice with { IsCorrect = index == 0 })
                .ToList();
        }

        return new ExamImportParsedQuestion(
            QuestionId: Guid.NewGuid(),
            OrderIndex: orderIndex,
            QuestionType: "MCQ",
            Content: stem,
            Score: score,
            Explanation: explanation,
            Choices: choices,
            Options: null,
            ReviewIssues: [],
            Sequence: orderIndex,
            Stem: stem,
            Answer: modelAnswer,
            Answers: correctLabels.Count > 0 ? correctLabels.ToList() : null,
            Rubric: null);
    }

    private static ExamImportParsedQuestion MapEssay(JsonElement question, int orderIndex)
    {
        var stem = ReadString(question, "stem") ?? string.Empty;
        var score = ReadDecimal(question, "score") ?? 1m;
        var finalAnswer = NormalizeNewlines(ReadString(question, "finalAnswer", "final_answer") ?? string.Empty);
        var pitfalls = ReadStringArray(question, "commonPitfalls", "common_pitfalls");
        var strategySteps = ReadStringArray(question, "strategySteps", "strategy_steps");
        string? rubric = null;
        string? explanation = string.IsNullOrWhiteSpace(finalAnswer) ? null : finalAnswer;

        if (question.TryGetProperty("solutionMethod", out var methodElement)
            || question.TryGetProperty("solution_method", out methodElement))
        {
            // Prefer checkpoint expected outcomes as the teacher-facing sample solution;
            // final_answer alone is often a short key and may disagree with the barem steps.
            var sampleFromBarem = BuildSampleAnswerFromCheckpoints(methodElement);
            if (!string.IsNullOrWhiteSpace(sampleFromBarem))
            {
                explanation = sampleFromBarem;
            }

            var rubricFinalAnswer = !string.IsNullOrWhiteSpace(explanation) ? explanation! : finalAnswer;
            rubric = BuildRubricJson(stem, rubricFinalAnswer, methodElement, pitfalls, strategySteps);
            if (string.IsNullOrWhiteSpace(explanation)
                && methodElement.ValueKind == JsonValueKind.Object)
            {
                explanation = ReadString(methodElement, "methodName", "method_name");
            }
        }

        return new ExamImportParsedQuestion(
            QuestionId: Guid.NewGuid(),
            OrderIndex: orderIndex,
            QuestionType: "ESSAY",
            Content: stem,
            Score: score,
            Explanation: explanation,
            Choices: [],
            Options: null,
            ReviewIssues: [],
            Sequence: orderIndex,
            Stem: stem,
            Answer: explanation ?? finalAnswer,
            Rubric: rubric);
    }

    private static string BuildSampleAnswerFromCheckpoints(JsonElement methodElement)
    {
        if (methodElement.ValueKind != JsonValueKind.Object)
        {
            return string.Empty;
        }

        if (!methodElement.TryGetProperty("checkpoints", out var checkpoints)
            || checkpoints.ValueKind != JsonValueKind.Array)
        {
            return string.Empty;
        }

        var parts = new List<string>();
        foreach (var checkpoint in checkpoints.EnumerateArray())
        {
            if (checkpoint.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var outcome = NormalizeNewlines(
                ReadString(checkpoint, "expectedOutcome", "expected_outcome", "solutionKey", "solution_key")
                ?? string.Empty);
            if (string.IsNullOrWhiteSpace(outcome))
            {
                continue;
            }

            parts.Add(outcome.Trim());
        }

        return parts.Count == 0 ? string.Empty : string.Join("\n\n", parts);
    }

    private static string NormalizeNewlines(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        // LLM sometimes returns literal "\n" sequences instead of real line breaks.
        return value
            .Replace("\\r\\n", "\n", StringComparison.Ordinal)
            .Replace("\\n", "\n", StringComparison.Ordinal)
            .Replace("\\r", "\n", StringComparison.Ordinal);
    }

    private static string BuildRubricJson(
        string stem,
        string finalAnswer,
        JsonElement methodElement,
        IReadOnlyList<string> pitfalls,
        IReadOnlyList<string> strategySteps)
    {
        var payload = new Dictionary<string, object?>
        {
            ["coreConcept"] = stem.Length > 120 ? stem[..120] : stem,
            ["finalAnswer"] = finalAnswer,
            ["strategySteps"] = strategySteps,
            ["methods"] = new[] { methodElement },
            ["commonPitfalls"] = pitfalls
        };
        return JsonSerializer.Serialize(payload, JsonOptions);
    }

    private static string? ReadString(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
            {
                return value.GetString();
            }
        }

        return null;
    }

    private static IReadOnlyList<string> ReadStringArray(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            return value.EnumerateArray()
                .Where(item => item.ValueKind == JsonValueKind.String)
                .Select(item => item.GetString() ?? string.Empty)
                .Where(item => item.Length > 0)
                .ToList();
        }

        return [];
    }

    private static decimal? ReadDecimal(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.Number when value.TryGetDecimal(out var number) => number,
            JsonValueKind.String when decimal.TryParse(
                value.GetString(),
                NumberStyles.Number,
                CultureInfo.InvariantCulture,
                out var parsed) => parsed,
            _ => null
        };
    }
}
