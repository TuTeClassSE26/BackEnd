using TuteClass.Application.Services.EssayGrading;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments.Helpers;

public static class AssignmentGenerationResultMapper
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly Regex LiteralNewline = new(
        @"\\r\\n|\\n(?!(?:abla|eq|ewline|gtr|less|ot|subseteqq?|supseteqq?|u)(?![A-Za-z])|e(?![A-Za-z).]))|\\r(?!(?:ightarrow|ight|ho|angle|ceil|floor)(?![A-Za-z]))",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static ExamImportParsedResult ToExamImportResult(
        string examName,
        IReadOnlyList<JsonElement> questions,
        IReadOnlyDictionary<int, Guid>? questionIdentities = null)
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
            orderIndex++;
            if (questionType is "true_false" or "truefalse")
            {
                mapped.Add(MapTrueFalse(question, orderIndex, ResolveIdentity(question, questionIdentities)));
                continue;
            }

            if (questionType is "mcq")
            {
                mapped.Add(MapMcq(question, orderIndex, ResolveIdentity(question, questionIdentities)));
                continue;
            }

            if (questionType is "essay")
            {
                mapped.Add(MapEssay(question, orderIndex, ResolveIdentity(question, questionIdentities)));
                continue;
            }

            // Unknown types are skipped so publish is not blocked.
            orderIndex--;
        }

        // Preserve upstream source sequence independently of display order.
        // The integration service validates missing/duplicate/invalid source sequences before calling this adapter.
        var supported = questions.Where(q => q.ValueKind == JsonValueKind.Object &&
            ReadString(q, "questionType", "question_type")?.Trim().ToLowerInvariant() is "mcq" or "true_false" or "truefalse" or "essay").ToArray();
        for (var i = 0; i < mapped.Count; i++)
            if (supported[i].TryGetProperty("sequence", out var sequence) && sequence.TryGetInt32(out var value) && value > 0)
                mapped[i] = mapped[i] with { Sequence = value };

        return new ExamImportParsedResult(
            ExamName: examName,
            Subject: null,
            Grade: null,
            DurationMinutes: null,
            TotalScore: mapped.Sum(q => q.Score ?? 0m),
            Questions: mapped,
            ReviewIssues: []);
    }

    public static ExamImportParsedResult ApplyMatrixTags(
        ExamImportParsedResult result,
        IReadOnlyList<JsonElement> rawQuestions,
        IReadOnlyList<QuestionTagSlot> slots)
    {
        if (result.Questions is not { Count: > 0 } questions || slots.Count == 0)
        {
            return result;
        }

        var slotBySequence = slots
            .Where(slot => slot.Sequence > 0)
            .GroupBy(slot => slot.Sequence)
            .Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.First());
        var difficultyBySequence = new Dictionary<int, string>();
        foreach (var raw in rawQuestions)
        {
            if (raw.ValueKind != JsonValueKind.Object
                || !raw.TryGetProperty("sequence", out var sequence)
                || !sequence.TryGetInt32(out var value)
                || value <= 0)
            {
                continue;
            }

            var difficulty = ReadString(raw, "difficulty");
            if (!string.IsNullOrWhiteSpace(difficulty))
            {
                difficultyBySequence[value] = difficulty;
            }
        }

        var tagged = questions.Select(question => StampMatrixTag(question, slotBySequence, difficultyBySequence)).ToList();
        return result with { Questions = tagged };
    }

    private static ExamImportParsedQuestion StampMatrixTag(
        ExamImportParsedQuestion question,
        IReadOnlyDictionary<int, QuestionTagSlot> slotBySequence,
        IReadOnlyDictionary<int, string> difficultyBySequence)
    {
        if (question.Sequence is not int sequence || !slotBySequence.TryGetValue(sequence, out var slot))
        {
            return question;
        }

        var issues = question.ReviewIssues?.ToList() ?? [];
        if (difficultyBySequence.TryGetValue(sequence, out var difficulty)
            && !string.Equals(difficulty, QuestionTagPlan.ToDifficulty(slot.CognitiveLevel), StringComparison.OrdinalIgnoreCase))
        {
            issues.Add(new ExamImportReviewIssue(
                Code: "difficultyMismatch",
                Message: "Độ khó AI trả về khác mức độ đã chọn trên ma trận. Giữ mức độ của ma trận.",
                Severity: "warning",
                Field: "cognitiveLevel"));
        }

        return question with
        {
            CurriculumNodeId = slot.KnowledgeNodeId,
            CognitiveLevel = slot.CognitiveLevel.ToString(),
            TagSource = QuestionTagSource.Matrix.ToString(),
            TagConfidence = null,
            TagConfirmed = true,
            ReviewIssues = issues
        };
    }

    private static Guid ResolveIdentity(JsonElement question, IReadOnlyDictionary<int, Guid>? identities)
    {
        if (identities is null) return Guid.NewGuid();
        if (!question.TryGetProperty("sequence", out var sequence) || sequence.ValueKind != JsonValueKind.Number
            || !sequence.TryGetInt32(out var value) || !identities.TryGetValue(value, out var id) || id == Guid.Empty)
            throw new ExamImportEventContractException("Missing persisted source question identity.");
        return id;
    }

    private static ExamImportParsedQuestion MapMcq(JsonElement question, int orderIndex, Guid questionId)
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

        // Prefer verified keys only. Do not expose modelAnswer as Answer when it
        // disagrees with correctLabels — ExamImportResultLoader would OR both and
        // mark multiple choices correct (FE "Nhiều đáp án").
        string? answerKey = null;
        if (correctLabels.Count > 0)
        {
            answerKey = correctLabels.First();
        }
        else if (!string.IsNullOrWhiteSpace(modelAnswer))
        {
            answerKey = modelAnswer;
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
            QuestionId: questionId,
            OrderIndex: orderIndex,
            QuestionType: "MCQ",
            Content: stem,
            Score: score,
            Explanation: explanation,
            Choices: choices,
            Options: null,
            ReviewIssues: MapVerificationReviewIssues(question),
            Sequence: orderIndex,
            Stem: stem,
            Answer: answerKey,
            Answers: correctLabels.Count > 0 ? correctLabels.ToList() : null,
            Rubric: null);
    }

    private static ExamImportParsedQuestion MapTrueFalse(JsonElement question, int orderIndex, Guid questionId)
    {
        var stem = ReadString(question, "stem") ?? string.Empty;
        var score = ReadDecimal(question, "score") ?? 1m;
        var explanation = ReadString(question, "solution");
        var choices = new List<ExamImportParsedChoice>();
        if (question.TryGetProperty("statements", out var statementsElement)
            && statementsElement.ValueKind == JsonValueKind.Array)
        {
            var statementIndex = 0;
            foreach (var statement in statementsElement.EnumerateArray())
            {
                statementIndex++;
                var label = ReadString(statement, "id")?.Trim().ToLowerInvariant();
                if (string.IsNullOrWhiteSpace(label))
                {
                    label = ((char)('a' + statementIndex - 1)).ToString();
                }

                var content = ReadString(statement, "content") ?? string.Empty;
                var isCorrect = ReadNullableBool(statement, "isCorrect", "is_correct") ?? false;
                choices.Add(new ExamImportParsedChoice(
                    OptionId: Guid.NewGuid(),
                    Content: content,
                    IsCorrect: isCorrect,
                    OrderIndex: statementIndex,
                    Label: label));
            }
        }

        return new ExamImportParsedQuestion(
            QuestionId: questionId,
            OrderIndex: orderIndex,
            QuestionType: "TRUE_FALSE",
            Content: stem,
            Score: score,
            Explanation: explanation,
            Choices: choices,
            Options: null,
            ReviewIssues: MapVerificationReviewIssues(question),
            Sequence: orderIndex,
            Stem: stem,
            Answer: null,
            Answers: null,
            Rubric: null);
    }

    private static ExamImportParsedQuestion MapEssay(JsonElement question, int orderIndex, Guid questionId)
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

            var alternatives = question.TryGetProperty("alternativeMethods", out var altElement)
                || question.TryGetProperty("alternative_methods", out altElement)
                ? altElement.ValueKind == JsonValueKind.Array
                    ? altElement.EnumerateArray().Where(m => m.ValueKind == JsonValueKind.Object).ToList()
                    : []
                : new List<JsonElement>();
            var reviewWarnings = ReadStringArray(question, "reviewWarnings", "review_warnings");
            // No checkpoints means no rubric was generated: an empty one must not be stored as an AI draft.
            if (!string.IsNullOrWhiteSpace(sampleFromBarem))
                rubric = BuildRubricJson(stem, finalAnswer, methodElement, alternatives, pitfalls, strategySteps, reviewWarnings);
            if (string.IsNullOrWhiteSpace(explanation)
                && methodElement.ValueKind == JsonValueKind.Object)
            {
                explanation = ReadString(methodElement, "methodName", "method_name");
            }
        }

        return new ExamImportParsedQuestion(
            QuestionId: questionId,
            OrderIndex: orderIndex,
            QuestionType: "ESSAY",
            Content: stem,
            Score: score,
            Explanation: explanation,
            Choices: [],
            Options: null,
            ReviewIssues: MapVerificationReviewIssues(question),
            Sequence: orderIndex,
            Stem: stem,
            Answer: explanation ?? finalAnswer,
            Rubric: rubric);
    }

    internal static IReadOnlyList<ExamImportReviewIssue> MapVerificationReviewIssues(JsonElement question)
    {
        var status = ReadString(question, "verificationStatus", "verification_status")?.Trim().ToLowerInvariant();
        // A figure that could not be drawn needs no teacher action: the stem was rewritten in words.
        var rawReasons = ReadStringArray(question, "rejectReasons", "reject_reasons")
            .Where(reason => !string.Equals(reason.Trim(), "figure_not_drawn", StringComparison.OrdinalIgnoreCase))
            .ToList();
        // The verifier's key is already the stored answer; a generator/verifier disagreement is not a teacher task.
        var reasons = rawReasons
            .Where(reason => !string.Equals(reason.Trim(), "llm_verifier_conflict", StringComparison.OrdinalIgnoreCase))
            .ToList();
        var needsReview = status is "needs_review" or "needs-review";
        if (reasons.Count == 0 && rawReasons.Count > 0)
        {
            return [];
        }
        if (reasons.Count == 0 && !needsReview)
        {
            return [];
        }

        if (reasons.Count == 0)
        {
            return
            [
                new ExamImportReviewIssue(
                    Code: "aiVerificationNeedsReview",
                    Message: HumanizeRejectReason("needs_review"),
                    Severity: "warning",
                    Field: null,
                    IssueId: Guid.NewGuid())
            ];
        }

        return reasons
            .Select(reason => new ExamImportReviewIssue(
                Code: ToReviewIssueCode(reason),
                Message: HumanizeRejectReason(reason),
                Severity: "warning",
                Field: null,
                IssueId: Guid.NewGuid()))
            .ToList();
    }

    private static string ToReviewIssueCode(string reason)
    {
        var trimmed = reason.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return "aiVerificationNeedsReview";
        }

        // Stable camelCase-ish codes for FE i18n keys.
        return trimmed switch
        {
            "llm_verifier_conflict" => "llmVerifierConflict",
            "llm_verifier_unsure" => "llmVerifierUnsure",
            "llm_review_fix_failed" => "llmReviewFixFailed",
            "openai_prompt_rejected" => "openaiPromptRejected",
            "essay_stem_invalid" => "essayStemInvalid",
            "multiple_valid_choices" => "multipleValidChoices",
            "missing_correct_choice" => "missingCorrectChoice",
            "no compatible checker" => "noCompatibleChecker",
            "model answer disagrees with checked key" => "modelAnswerDisagrees",
            "equivalent choices" => "equivalentChoices",
            "stem is too close to a retrieved sample problem" => "nearCopySample",
            "duplicate within assignment" => "duplicateWithinAssignment",
            "stem does not ask a task" => "stemHasNoTask",
            "latex braces or dollar signs are unbalanced" => "invalidLatex",
            "options are incomplete or duplicated" => "optionsInvalid",
            "figure_answer_mismatch" => "figureAnswerMismatch",
            "figure_below_difficulty" => "figureBelowDifficulty",
            _ => "aiVerification:" + trimmed
        };
    }

    private static string HumanizeRejectReason(string reason)
    {
        return reason.Trim().ToLowerInvariant() switch
        {
            "needs_review" or "needs-review" => "AI đánh dấu câu này cần giáo viên kiểm tra lại.",
            "llm_verifier_conflict" => "Đáp án generator xung đột với LLM verifier độc lập.",
            "llm_verifier_unsure" => "LLM verifier không chắc — cần giáo viên xem lại.",
            "llm_review_fix_failed" => "LLM review/fix không trả được đáp án hợp lệ — cần giáo viên xem lại.",
            "openai_prompt_rejected" => "OpenAI từ chối prompt (policy) — câu này cần giáo viên xem lại hoặc tạo lại.",
            "essay_stem_invalid" => "Stem yêu cầu tìm đối tượng không tồn tại — cần tạo lại câu hỏi.",
            "multiple_valid_choices" => "Nhiều hơn một phương án đúng toán — cần chỉnh lại lựa chọn.",
            "missing_correct_choice" => "Không có phương án đúng khớp đáp án — cần chỉnh lại lựa chọn.",
            "no compatible checker" => "Chưa có checker tự động phù hợp cho dạng câu này.",
            "model answer disagrees with checked key" => "Đáp án model không khớp khóa đã kiểm tra.",
            "equivalent choices" => "Các phương án tương đương nhau — cần chỉnh lại.",
            "stem is too close to a retrieved sample problem" => "Đề quá giống mẫu trong kho kiến thức.",
            "duplicate within assignment" => "Câu trùng ý với câu khác trong cùng đề.",
            "stem does not ask a task" => "Stem chưa nêu rõ yêu cầu cho học sinh.",
            "latex braces or dollar signs are unbalanced" => "LaTeX chưa cân bằng dấu ngoặc hoặc $.",
            "options are incomplete or duplicated" => "Phương án thiếu hoặc bị trùng.",
            "figure_answer_mismatch" => "Đáp án AI đưa ra không khớp với số đo đo được trên hình đã dựng; câu đã được chuyển thành câu chữ. Cần kiểm tra lại đáp án trước khi xuất bản.",
            "figure_below_difficulty" => "Hình AI dựng được còn đơn giản so với mức độ khó đã chọn (ít bước dựng hoặc thiếu yếu tố như tiếp tuyến, cát tuyến, đường cao). Nên nâng độ khó của đề hoặc hạ mức độ của câu.",
            _ => string.IsNullOrWhiteSpace(reason)
                ? "Câu hỏi cần kiểm tra lại trước khi xuất bản."
                : $"AI verification: {reason.Trim()}"
        };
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

        // Literal "\n" / "\r" become line breaks. A following letter is a LaTeX command.
        return LiteralNewline.Replace(value, "\n");
    }

    private static string BuildRubricJson(
        string stem,
        string finalAnswer,
        JsonElement methodElement,
        IReadOnlyList<JsonElement> alternativeMethods,
        IReadOnlyList<string> pitfalls,
        IReadOnlyList<string> strategySteps,
        IReadOnlyList<string> reviewWarnings)
    {
        var payload = new Dictionary<string, object?>
        {
            ["coreConcept"] = stem.Length > 120 ? stem[..120] : stem,
            ["finalAnswer"] = finalAnswer,
            ["strategySteps"] = strategySteps,
            // Primary method first; other accepted ways to solve it follow (graded by whichever the student used).
            ["methods"] = new[] { methodElement }.Concat(alternativeMethods).ToArray(),
            ["commonPitfalls"] = pitfalls,
            // Written by AI and not confirmed by the teacher yet (see AiDraftRubricReview).
            ["isOfficial"] = false,
            ["finalAnswerSource"] = AiDraftRubricReview.AiSource
        };
        // The AI's remaining self-check doubts, shown in the rubric editor until the teacher confirms.
        var warnings = CommonPitfallRules.CleanReviewWarnings(reviewWarnings);
        if (warnings is not null) payload["reviewWarnings"] = warnings;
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

    private static bool? ReadNullableBool(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (!element.TryGetProperty(name, out var value))
            {
                continue;
            }

            return value.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => null
            };
        }

        return null;
    }
}
