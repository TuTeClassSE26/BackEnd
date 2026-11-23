using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TuteClass.Application.Services.Assignments.Models;

namespace TuteClass.Application.Services.Assignments.Helpers;

/// <summary>
/// Content revision of one question in an import review: a hash of everything a teacher edit can change
/// (text, type, explanation, rubric, choices, tags). Score and order are excluded because they are saved by
/// their own endpoint. A client that edits from an older revision must not overwrite a newer one (two tabs,
/// another device, an AI batch result), so the save is rejected instead of silently replacing it.
/// </summary>
public static class ExamImportQuestionRevision
{
    public static string Of(ExamImportReviewQuestionDto question)
    {
        ArgumentNullException.ThrowIfNull(question);
        var canonical = new
        {
            content = question.Content ?? string.Empty,
            type = (question.QuestionType ?? string.Empty).ToUpperInvariant(),
            explanation = question.Explanation ?? string.Empty,
            rubric = question.Rubric ?? string.Empty,
            choices = question.Choices.OrderBy(c => c.OrderIndex)
                .Select(c => new { c.Content, c.IsCorrect, c.OrderIndex }).ToArray(),
            node = question.CurriculumNodeId,
            level = question.CognitiveLevel ?? string.Empty,
            confirmed = question.TagConfirmed,
        };
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(canonical)));
        return Convert.ToHexString(hash, 0, 16).ToLowerInvariant();
    }

    public static ExamImportReviewQuestionDto WithRevision(ExamImportReviewQuestionDto question)
        => question with { ContentRevision = Of(question) };
}
