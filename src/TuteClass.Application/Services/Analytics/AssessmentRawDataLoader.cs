using System.Text.Json;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Analytics.Models;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Curriculum;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Analytics;

public sealed class AssessmentRawDataLoader(
    IAnalyticsRepository analyticsRepository,
    IClassRepository classRepository) : IAssessmentRawDataLoader
{
    public async Task<AssessmentRawBundle> LoadAsync(
        AssessmentScope scope,
        CancellationToken cancellationToken = default)
    {
        var attempts = await analyticsRepository.GetGradedAttemptsForStudentClassAsync(
            scope.StudentId, scope.ClassId, scope.FromUtc, scope.ToUtcExclusive, cancellationToken);

        var nodeIds = attempts
            .SelectMany(a => a.Assignment.Questions)
            .Where(q => q.CurriculumNodeId.HasValue)
            .Select(q => q.CurriculumNodeId!.Value)
            .Distinct()
            .ToList();
        var nodes = await analyticsRepository.GetCurriculumNodesByIdsAsync(nodeIds, cancellationToken);
        var curriculum = nodes.ToDictionary(
            kv => kv.Key,
            kv => new RawCurriculumNode(
                kv.Value.CurriculumNodeId,
                string.IsNullOrWhiteSpace(kv.Value.Code) ? kv.Value.CurriculumNodeId.ToString() : kv.Value.Code,
                kv.Value.Name,
                kv.Value.ParentId,
                kv.Value.NodeType.ToString()));

        var rawAttempts = attempts.Select(MapAttempt).ToList();

        var attendance = await classRepository.GetStudentSessionAttendanceAsync(
            scope.ClassId, scope.StudentId, cancellationToken);
        var sessions = attendance
            .Where(a => scope.FromUtc is null || a.StartDateTime >= scope.FromUtc)
            .Where(a => scope.ToUtcExclusive is null || a.StartDateTime < scope.ToUtcExclusive)
            .Select(a => new RawSessionData(
                a.SessionId,
                a.StartDateTime,
                string.Equals(a.AttendanceStatus, "Present", StringComparison.OrdinalIgnoreCase),
                a.SessionStatus))
            .ToList();

        return new AssessmentRawBundle(rawAttempts, sessions, curriculum);
    }

    private static RawAttemptData MapAttempt(AssignmentAttempt attempt)
    {
        var answerMap = attempt.StudentAnswers
            .Where(a => !a.IsDeleted)
            .GroupBy(a => a.QuestionId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.UpdatedAt ?? x.CreatedAt).First());

        var questions = attempt.Assignment.Questions
            .Where(q => !q.IsDeleted)
            .OrderBy(q => q.OrderIndex)
            .Select(q => MapQuestion(q, answerMap, attempt))
            .ToList();

        var isGraded = string.Equals(attempt.Status, AttemptStatuses.Graded, StringComparison.OrdinalIgnoreCase)
            || attempt.Score.HasValue;

        return new RawAttemptData(
            attempt.AttemptId,
            attempt.AssignmentId,
            attempt.Assignment.Title,
            isGraded,
            attempt.SubmittedAt,
            attempt.StartedAt,
            attempt.Assignment.DurationMinutes,
            questions);
    }

    private static RawQuestionData MapQuestion(
        AssignmentQuestion question,
        IReadOnlyDictionary<Guid, StudentAnswer> answerMap,
        AssignmentAttempt attempt)
    {
        answerMap.TryGetValue(question.QuestionId, out var answer);
        var hasAnswer = IsAttempted(question, answer);
        var earned = ResolveEarnedScore(question, answer, attempt);
        var scoreReady = !IsEssay(question) || IsTeacherConfirmed(answer, attempt);
        var gradingStatus = !scoreReady
            ? "PENDING"
            : earned.HasValue || hasAnswer
                ? "FINAL"
                : "UNGRADED";

        var steps = ParseEssaySteps(question, answer, attempt);

        return new RawQuestionData(
            question.QuestionId,
            hasAnswer,
            earned,
            question.Score,
            gradingStatus,
            IsExcluded: false,
            question.CurriculumNodeId,
            question.TagConfirmed,
            question.CognitiveLevel?.ToAssessmentGroup().ToString(),
            steps);
    }

    private static IReadOnlyList<RawEssayStep> ParseEssaySteps(
        AssignmentQuestion question,
        StudentAnswer? answer,
        AssignmentAttempt attempt)
    {
        if (!IsEssay(question) || answer is null || !IsTeacherConfirmed(answer, attempt))
        {
            return [];
        }

        if (string.IsNullOrWhiteSpace(answer.AiFeedbackJson))
        {
            return [];
        }

        try
        {
            using var doc = JsonDocument.Parse(answer.AiFeedbackJson);
            if (!TryGetSteps(doc.RootElement, out var steps))
            {
                return [];
            }

            // Index all errorIds in this question for broken-root detection (K4).
            var allErrorIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var step in steps.EnumerateArray())
            {
                if (!TryGetErrors(step, out var errorsEl))
                    continue;
                foreach (var err in errorsEl.EnumerateArray())
                {
                    var id = GetString(err, "errorId") ?? GetString(err, "ErrorId") ?? GetString(err, "error_id");
                    if (!string.IsNullOrWhiteSpace(id))
                        allErrorIds.Add(id);
                }
            }

            var result = new List<RawEssayStep>();
            var seenErrorIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var emittedTaxonomy = false;

            foreach (var step in steps.EnumerateArray())
            {
                var stepName = GetString(step, "stepName")
                    ?? GetString(step, "StepName")
                    ?? GetString(step, "description")
                    ?? "step";

                if (!TryGetErrors(step, out var errorsEl))
                {
                    // Legacy coarse step signal when no errors[] on this step.
                    var status = GetString(step, "status") ?? GetString(step, "Status");
                    var kind = StudentAssessmentCalculator.MapFirstErrorKind(status);
                    var verified = GetBool(step, "teacherVerified") || GetBool(step, "TeacherVerified");
                    result.Add(new RawEssayStep(stepName, kind, verified));
                    continue;
                }

                var stepHadTaxonomy = false;
                foreach (var err in errorsEl.EnumerateArray())
                {
                    stepHadTaxonomy = true;
                    var errorId = GetString(err, "errorId") ?? GetString(err, "ErrorId") ?? GetString(err, "error_id");
                    var verification = GetString(err, "verificationStatus")
                        ?? GetString(err, "VerificationStatus")
                        ?? "AI_DETECTED";
                    var category = GetString(err, "category") ?? GetString(err, "Category");
                    var errorCode = GetString(err, "errorCode") ?? GetString(err, "ErrorCode") ?? GetString(err, "error_code");
                    var rootErrorId = GetString(err, "rootErrorId") ?? GetString(err, "RootErrorId") ?? GetString(err, "root_error_id");
                    if (string.IsNullOrWhiteSpace(rootErrorId))
                        rootErrorId = null;

                    var isTeacherVerified = string.Equals(verification, "TEACHER_VERIFIED", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(verification, "TEACHER_CORRECTED", StringComparison.OrdinalIgnoreCase);

                    // Observed (unverified) AI signals — not counted as verified.
                    if (!isTeacherVerified)
                    {
                        if (!string.IsNullOrWhiteSpace(errorId) && seenErrorIds.Add(errorId!))
                        {
                            result.Add(new RawEssayStep(
                                stepName,
                                category ?? StudentAssessmentCalculator.MapFirstErrorKind(GetString(step, "status")),
                                IsVerified: false,
                                ErrorId: errorId,
                                Category: category,
                                ErrorCode: errorCode,
                                VerificationStatus: verification,
                                RootErrorId: rootErrorId));
                        }
                        continue;
                    }

                    // K4: only root errors; broken rootErrorId does not promote.
                    if (rootErrorId is not null)
                    {
                        if (!allErrorIds.Contains(rootErrorId))
                            continue; // broken pointer — skip, do not promote
                        continue; // consequential — not an independent root
                    }

                    if (string.IsNullOrWhiteSpace(errorId) || !seenErrorIds.Add(errorId!))
                        continue;

                    emittedTaxonomy = true;
                    result.Add(new RawEssayStep(
                        stepName,
                        category,
                        IsVerified: true,
                        ErrorId: errorId,
                        Category: category,
                        ErrorCode: errorCode,
                        VerificationStatus: verification,
                        RootErrorId: null));
                }

                // Steps with empty errors[] array: optional coarse fallback only if no taxonomy emitted for answer yet.
                if (!stepHadTaxonomy || errorsEl.GetArrayLength() == 0)
                {
                    var status = GetString(step, "status") ?? GetString(step, "Status");
                    var kind = StudentAssessmentCalculator.MapFirstErrorKind(status);
                    var verified = GetBool(step, "teacherVerified") || GetBool(step, "TeacherVerified");
                    if (!emittedTaxonomy)
                        result.Add(new RawEssayStep(stepName, kind, verified));
                }
            }

            return result;
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static bool TryGetErrors(JsonElement step, out JsonElement errors)
    {
        if (step.TryGetProperty("errors", out errors) || step.TryGetProperty("Errors", out errors))
            return errors.ValueKind == JsonValueKind.Array;
        errors = default;
        return false;
    }

    private static bool IsAttempted(AssignmentQuestion question, StudentAnswer? answer)
    {
        if (answer is null || answer.IsDeleted)
        {
            return false;
        }

        if (IsEssay(question))
        {
            return !string.IsNullOrWhiteSpace(answer.AnswerText)
                || answer.Attachments.Any(a => !a.IsDeleted);
        }

        return answer.SelectedOptionId.HasValue || !string.IsNullOrWhiteSpace(answer.AnswerText);
    }

    private static decimal? ResolveEarnedScore(
        AssignmentQuestion question,
        StudentAnswer? answer,
        AssignmentAttempt attempt)
    {
        if (answer?.Score is null)
        {
            return null;
        }

        if (IsEssay(question) && !IsTeacherConfirmed(answer, attempt))
        {
            return null;
        }

        return answer.Score;
    }

    private static bool IsTeacherConfirmed(StudentAnswer? answer, AssignmentAttempt attempt)
    {
        if (attempt.GradesPublishedAt.HasValue)
        {
            return true;
        }

        if (answer is null)
        {
            return false;
        }

        return answer.GradedBy is GradedByTypes.TeacherManual
            or GradedByTypes.AiAssistedApproved
            or GradedByTypes.AiOverridden;
    }

    private static bool IsEssay(AssignmentQuestion question) =>
        string.Equals(question.QuestionType, "ESSAY", StringComparison.OrdinalIgnoreCase);

    private static bool TryGetSteps(JsonElement root, out JsonElement steps)
    {
        if (root.TryGetProperty("step_evaluations", out steps) || root.TryGetProperty("stepEvaluations", out steps))
        {
            return steps.ValueKind == JsonValueKind.Array;
        }

        if (root.TryGetProperty("evaluation", out var evaluation)
            && evaluation.TryGetProperty("stepEvaluations", out steps))
        {
            return steps.ValueKind == JsonValueKind.Array;
        }

        steps = default;
        return false;
    }

    private static bool GetBool(JsonElement el, string name) =>
        el.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.True;

    private static string? GetString(JsonElement el, string name) =>
        el.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
}
