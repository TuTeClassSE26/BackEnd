using System.Text.Json;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments.Helpers;

/// <summary>
/// Records that the AI could not grade one essay answer, without destroying work that already exists.
/// </summary>
public static class EssayAiFailure
{
    public const string InvalidAiResultCode = "INVALID_AI_RESULT";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    /// <summary>
    /// Marks the answer AI_FAILED unless something worth keeping is already there: a teacher decision
    /// (confirmed, or a score typed by hand) or a previous AI suggestion (a failed regrade keeps the old one).
    /// Returns true when the answer was marked failed.
    /// </summary>
    public static bool Mark(AssignmentAttempt attempt, Guid questionId, string? errorCode, string? errorMessage, Guid? jobId)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        // Published grades are final: the student keeps seeing the released result.
        if (attempt.GradesPublishedAt is not null) return false;
        var answer = attempt.StudentAnswers.FirstOrDefault(a => a.QuestionId == questionId);
        if (answer is null)
        {
            answer = new StudentAnswer
            {
                AnswerId = Guid.NewGuid(),
                AttemptId = attempt.AttemptId,
                QuestionId = questionId,
                AnswerText = string.Empty
            };
            attempt.StudentAnswers.Add(answer);
        }
        else if (answer.GradingStatus == GradingStatuses.TeacherConfirmed
                 || EssayAnswerGuards.HasTeacherTypedScore(answer)
                 || HasAiSuggestion(answer))
        {
            return false;
        }

        answer.GradingStatus = GradingStatuses.AiFailed;
        answer.AiSuggestedScore = null;
        answer.AiFeedbackJson = JsonSerializer.Serialize(
            new { status = "FAILED", errorCode, errorMessage, jobId }, JsonOptions);
        return true;
    }

    /// <summary>An AI result that cannot be stored (bad step pair, malformed JSON): fail that question, not the whole message.</summary>
    public static bool IsInvalidAiResult(Exception exception) =>
        exception is BadRequestException or JsonException or FormatException or InvalidOperationException
            or ArgumentException or KeyNotFoundException;

    private static bool HasAiSuggestion(StudentAnswer answer) =>
        answer.AiSuggestedScore.HasValue && answer.GradingStatus == GradingStatuses.AiSuggested;
}
