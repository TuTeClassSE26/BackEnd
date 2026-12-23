using System.Text.Json;
using Microsoft.Extensions.Logging;
using TuteClass.Domain.Enums;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.Services.Assignments;

public sealed partial class AssignmentService
{
    private static readonly string[] EssayStepArrayNames =
    [
        "stepResults", "step_results", "stepEvaluations", "step_evaluations"
    ];

    private static readonly string[] EssayStepNestedNames =
    [
        "ai_result", "aiResult", "data", "result"
    ];

    /// <summary>
    /// Loads a question's published stem visual without letting one broken figure (storage outage,
    /// missing object, stale binding) take down the whole exam or result page: the question is shown
    /// without its picture and the failure is logged.
    /// </summary>
    private async Task<PublishedVisualDto?> TryGetPublishedVisualAsync(AssignmentQuestion question, CancellationToken cancellationToken)
    {
        if (stemVisualService is null || question.PublishedVisualOperationId is null) return null;
        try
        {
            return await stemVisualService.GetPublishedAsync(question, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception,
                "Could not load published stem visual; showing question without it. QuestionId={QuestionId}, OperationId={OperationId}",
                question.QuestionId, question.PublishedVisualOperationId);
            return null;
        }
    }

    private async Task<StudentAttemptResultDto> BuildVisibleResultAsync(AssignmentAttempt attempt, CancellationToken cancellationToken)
    {
        var allSubmitted = await assignmentRepository.HaveAllStudentsSubmittedAsync(
            attempt.Assignment.AssignmentId, attempt.Assignment.ClassId, cancellationToken);
        var canViewScore = IsScoreReleased(attempt);
        var showScores = canViewScore && AttemptStatuses.HasFinalScore(attempt.Status);
        var result = BuildResultDto(attempt);
        var answers = attempt.StudentAnswers.ToDictionary(a => a.QuestionId);
        var filesByQuestion = canViewScore
            ? await PresignStudentAnswerAttachmentsAsync(attempt.StudentAnswers, TimeSpan.FromMinutes(30), cancellationToken)
            : new Dictionary<Guid, IReadOnlyList<StudentAnswerAttachmentDto>>();
        var questions = new List<StudentQuestionResultDto>();
        if (canViewScore)
        {
            foreach (var q in attempt.Assignment.Questions.OrderBy(item => item.OrderIndex))
            {
                answers.TryGetValue(q.QuestionId, out var answer);
                var essay = string.Equals(q.QuestionType, "ESSAY", StringComparison.OrdinalIgnoreCase);
                var correctIds = showScores && !essay ? q.Options.Where(o => o.IsCorrect).Select(o => o.OptionId).ToList() : null;
                var steps = showScores && essay ? ReadEssaySteps(answer?.AiFeedbackJson) : showScores ? [] : null;
                filesByQuestion.TryGetValue(q.QuestionId, out var storedFiles);
                var files = new List<StudentReviewFileDto>();
                foreach (var file in storedFiles ?? [])
                {
                    var layers = showScores
                        ? (await assignmentRepository.GetAttemptAnswerAnnotationAsync(
                            attempt.AttemptId, q.QuestionId, file.AttachmentId, cancellationToken)) is { } stored
                            ? MapAnnotationSnapshot(attempt.AttemptId, q.QuestionId, file.AttachmentId, stored).Layers
                            : []
                        : [];
                    files.Add(new StudentReviewFileDto(
                        file.AttachmentId,
                        file.OriginalName,
                        file.ContentType,
                        ReviewFileKind(file),
                        ReviewFileUrl(file),
                        file.PreviewUrl,
                        layers));
                }

                questions.Add(new StudentQuestionResultDto(q.QuestionId, q.OrderIndex, q.QuestionType, q.Content, q.Score,
                    q.Options.OrderBy(o => o.OrderIndex).Select(o => new StudentChoiceDto(o.OptionId, o.Content, o.OrderIndex)).ToList(),
                    answer?.SelectedOptionId, answer?.AnswerText, showScores ? answer?.Score : null, correctIds,
                    correctIds is not null && answer?.SelectedOptionId is Guid selected ? correctIds.Contains(selected) : null,
                    showScores ? BlankToNull(answer?.Feedback) : null,
                    steps,
                    files,
                    await TryGetPublishedVisualAsync(q, cancellationToken)));
            }
        }
        return result with
        {
            AllStudentsCompleted = allSubmitted,
            CanViewScore = canViewScore,
            Questions = questions,
            Score = showScores ? result.Score : null, TotalScore = showScores ? result.TotalScore : null,
            CorrectCount = showScores ? result.CorrectCount : null, WrongCount = showScores ? result.WrongCount : null,
            UnansweredCount = showScores ? result.UnansweredCount : null,
            TeacherFeedback = showScores ? BlankToNull(attempt.TeacherFeedback) : null
        };
    }

    private static string? BlankToNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string ReviewFileKind(StudentAnswerAttachmentDto file)
    {
        var isImage = file.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);
        var isDocx = file.ContentType.Contains("wordprocessingml", StringComparison.OrdinalIgnoreCase)
            || file.OriginalName.EndsWith(".docx", StringComparison.OrdinalIgnoreCase)
            || file.FileName.EndsWith(".docx", StringComparison.OrdinalIgnoreCase);
        if (isImage) return "images";
        if (isDocx && string.IsNullOrWhiteSpace(file.PreviewUrl)) return "docx_preview";
        return "pdf";
    }

    private static string ReviewFileUrl(StudentAnswerAttachmentDto file) =>
        ReviewFileKind(file) == "images" ? file.Url : file.PreviewUrl ?? file.Url;

    private static IReadOnlyList<StudentEssayStepResultDto> ReadEssaySteps(string? json, int depth = 0)
    {
        if (depth > 4 || string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.String)
                return ReadEssaySteps(root.GetString(), depth + 1);

            var steps = FindStepArray(root, depth);
            if (steps is null) return [];
            return steps.Value.EnumerateArray().Select((step, index) => MapEssayStep(step, index + 1)).ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static JsonElement? FindStepArray(JsonElement element, int depth)
    {
        if (depth > 4 || element.ValueKind != JsonValueKind.Object && element.ValueKind != JsonValueKind.Array) return null;
        if (element.ValueKind == JsonValueKind.Array) return element;
        if (element.ValueKind != JsonValueKind.Object) return null;
        if (TryGetProperty(element, out var steps, EssayStepArrayNames) && steps.ValueKind == JsonValueKind.Array)
            return steps;

        foreach (var name in EssayStepNestedNames)
        {
            if (!TryGetProperty(element, out var nested, name)) continue;
            if (nested.ValueKind == JsonValueKind.String)
            {
                using var inner = ParseObject(nested.GetString());
                if (inner is null) continue;
                var found = FindStepArray(inner.RootElement, depth + 1);
                if (found is not null) return found.Value.Clone();
                continue;
            }

            var direct = FindStepArray(nested, depth + 1);
            if (direct is not null) return direct;
        }

        return null;
    }

    private static JsonDocument? ParseObject(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind is JsonValueKind.Object or JsonValueKind.Array) return document;
            document.Dispose();
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static StudentEssayStepResultDto MapEssayStep(JsonElement step, int fallbackNumber)
    {
        if (step.ValueKind == JsonValueKind.String)
        {
            return new StudentEssayStepResultDto(fallbackNumber, null, step.GetString() ?? string.Empty, "failed", null, null, null, null, false);
        }

        var number = ReadInt(step, "stepNumber", "step_number", "stepIndex", "step_index") ?? fallbackNumber;
        var stepName = BlankToNull(ReadString(step, "stepName", "step_name"));
        var description = ReadString(step, "description", "stepDescription", "step_description", "content", "text", "criteria", "name");
        if (string.IsNullOrWhiteSpace(description)) description = stepName ?? string.Empty;
        var awarded = ReadDecimal(step, "awardedScore", "awarded_score");
        var max = ReadDecimal(step, "maxScore", "max_score");
        var allocated = awarded is >= 0 && max is >= 0 && awarded <= max;
        return new StudentEssayStepResultDto(
            number,
            stepName,
            description.Trim(),
            NormalizeStepStatus(ReadString(step, "status", "gradingStatus", "state"), allocated ? awarded : null, allocated ? max : null),
            allocated ? awarded : null,
            allocated ? max : null,
            BlankToNull(ReadString(step, "feedback", "comment", "explanation")),
            BlankToNull(ReadString(step, "evidence")),
            ReadBool(step, "consequentialError", "consequential_error", "isConsequentialError"));
    }

    private static string NormalizeStepStatus(string? raw, decimal? awarded, decimal? max)
    {
        var status = (raw ?? string.Empty).Trim().ToUpperInvariant();
        if (status is "PASSED" or "CORRECT" or "SUCCESS" or "TRUE") return "passed";
        if (status is "PARTIAL" or "CALCULATION_ERROR" or "PARTIAL_CORRECT") return "partial";
        if (status is "FAILED" or "INCORRECT" or "WRONG" or "FALSE" or "SKIPPED") return "failed";
        if (max is > 0 && awarded is { } award && award >= max) return "passed";
        if (awarded is > 0) return "partial";
        return "failed";
    }

    private static bool TryGetProperty(JsonElement element, out JsonElement value, params string[] names)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (names.Any(name => string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)))
                {
                    value = property.Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }

    private static string? ReadString(JsonElement element, params string[] names) =>
        TryGetProperty(element, out var value, names) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int? ReadInt(JsonElement element, params string[] names)
    {
        if (!TryGetProperty(element, out var value, names)) return null;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)) return number;
        return value.ValueKind == JsonValueKind.String && int.TryParse(value.GetString(), out var parsed) ? parsed : null;
    }

    private static decimal? ReadDecimal(JsonElement element, params string[] names)
    {
        if (!TryGetProperty(element, out var value, names)) return null;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var number)) return number;
        return value.ValueKind == JsonValueKind.String && decimal.TryParse(value.GetString(), out var parsed) ? parsed : null;
    }

    private static bool ReadBool(JsonElement element, params string[] names) =>
        TryGetProperty(element, out var value, names) && value.ValueKind is JsonValueKind.True or JsonValueKind.False && value.GetBoolean();
}
