using System.Text.Json;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.Services.Assignments.Helpers;

/// <summary>
/// Persists MCQ wrong-answer metadata without inventing essay taxonomy knowledge codes (K5).
/// </summary>
public static class McqErrorCauseWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static bool IsMcq(AssignmentQuestion question) =>
        string.Equals(question.QuestionType, "MULTIPLE_CHOICE", StringComparison.OrdinalIgnoreCase)
        || string.Equals(question.QuestionType, "MCQ", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// When the selected option is wrong (or blank wrong score), write ERROR_CAUSE_UNKNOWN.
    /// Never maps to FORMULA/ALGEBRAIC/LOGICAL taxonomy codes.
    /// </summary>
    public static string? EnsureWrongAnswerUnknownCause(AssignmentQuestion question, StudentAnswer answer)
    {
        if (!IsMcq(question))
            return answer.AiFeedbackJson;

        var correctIds = question.Options
            .Where(o => !o.IsDeleted && o.IsCorrect)
            .Select(o => o.OptionId)
            .ToHashSet();

        var isWrong = answer.SelectedOptionId is { } selected
            ? !correctIds.Contains(selected)
            : answer.Score is decimal score && score < question.Score;

        if (!isWrong)
            return answer.AiFeedbackJson;

        // Do not overwrite richer essay-style JSON if somehow present.
        if (!string.IsNullOrWhiteSpace(answer.AiFeedbackJson)
            && answer.AiFeedbackJson.Contains("errorCause", StringComparison.OrdinalIgnoreCase)
            && answer.AiFeedbackJson.Contains("ERROR_CAUSE_UNKNOWN", StringComparison.OrdinalIgnoreCase))
            return answer.AiFeedbackJson;

        if (!string.IsNullOrWhiteSpace(answer.AiFeedbackJson)
            && (answer.AiFeedbackJson.Contains("step_evaluations", StringComparison.OrdinalIgnoreCase)
                || answer.AiFeedbackJson.Contains("stepEvaluations", StringComparison.OrdinalIgnoreCase)))
            return answer.AiFeedbackJson;

        return JsonSerializer.Serialize(new
        {
            resultStatus = "WRONG_ANSWER",
            errorCause = "ERROR_CAUSE_UNKNOWN"
        }, JsonOptions);
    }
}
