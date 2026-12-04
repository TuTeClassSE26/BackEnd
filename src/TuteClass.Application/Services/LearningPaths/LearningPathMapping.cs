using System.Text.Json.Nodes;
using TuteClass.Application.Services.LearningPaths.Content;
using TuteClass.Application.Services.LearningPaths.Models;
using TuteClass.Application.Services.LearningPaths.Planning;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.LearningPaths;

internal static class LearningPathMapping
{
    public static IReadOnlyList<int> ParseWeekdays(string csv) =>
        csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(int.Parse)
            .ToList();

    public static LearningPathSummaryDto ToSummary(LearningPath path)
    {
        var activities = LearningProgressEngine.OrderedActivities(path);
        var finished = activities.Count(LearningProgressEngine.IsFinished);
        var sessions = path.Stages.Where(s => !s.IsDeleted).SelectMany(s => s.Sessions.Where(x => !x.IsDeleted)).ToList();
        return new LearningPathSummaryDto(
            path.LearningPathId,
            path.ClassId,
            path.StudentId,
            path.Title,
            path.Status,
            path.Goal,
            path.LearnerTier,
            LearningPathPlanner.TierLabel(path.LearnerTier),
            path.StartDate,
            sessions.Count == 0 ? null : sessions.Max(s => s.ScheduledDate),
            path.Weeks,
            ParseWeekdays(path.Weekdays),
            path.SessionMinutes,
            finished,
            activities.Count,
            activities.Count == 0 ? 0m : Math.Round(finished * 100m / activities.Count, 1),
            activities.Where(a => a.Status == LearningActivityStatuses.Completed && a.Passed != false).Sum(a => a.XpReward),
            path.AiEnriched,
            path.HasPreTest,
            path.CreatedAt,
            path.PublishedAt,
            path.AdvancedTests);
    }

    /// <summary>Teacher list row: summary + current position + schedule lag, computed from the loaded tree.</summary>
    public static LearningPathTrackingDto ToTracking(LearningPath path, LearningPathDisplayNames names, DateOnly today)
    {
        var summary = ToSummary(path);
        var stages = path.Stages.Where(s => !s.IsDeleted).OrderBy(s => s.OrderIndex).ToList();
        var activities = LearningProgressEngine.OrderedActivities(path);
        var current = activities.FirstOrDefault(a => a.Status == LearningActivityStatuses.Available);
        var currentSession = current is null
            ? null
            : stages.SelectMany(s => s.Sessions).FirstOrDefault(x => x.SessionId == current.SessionId);
        var currentStage = currentSession is null ? null : stages.FirstOrDefault(s => s.StageId == currentSession.StageId);

        var completedStages = stages.Count(s =>
        {
            var own = s.Sessions.Where(x => !x.IsDeleted).SelectMany(x => x.Activities.Where(a => !a.IsDeleted)).ToList();
            return own.Count > 0 && own.All(LearningProgressEngine.IsFinished);
        });

        var running = path.Status == LearningPathStatuses.Published;
        var expected = running
            ? stages.SelectMany(s => s.Sessions.Where(x => !x.IsDeleted && x.ScheduledDate <= today))
                .Sum(x => x.Activities.Count(a => !a.IsDeleted))
            : 0;
        var behind = running ? Math.Max(0, expected - summary.CompletedActivities) : 0;

        var graded = activities.Where(a => a.AttemptCount > 0 && a.BestScorePercent.HasValue).ToList();
        var failed = activities.Count(a => a.Kind == LearningActivityKinds.Checkpoint && a.Passed == false);
        var lastActivity = activities.Where(a => a.AttemptCount > 0).Select(a => a.UpdatedAt ?? a.CompletedAt).Max();

        names.ClassNames.TryGetValue(path.ClassId, out var className);
        names.Students.TryGetValue(path.StudentId, out var student);

        return new LearningPathTrackingDto(
            summary,
            className ?? "Lớp",
            string.IsNullOrWhiteSpace(student.FullName) ? "Học sinh" : student.FullName,
            student.AvatarUrl,
            completedStages,
            stages.Count,
            currentStage?.Title,
            current?.ActivityId,
            current?.Title,
            current?.Kind,
            currentSession?.ScheduledDate,
            expected,
            behind,
            failed,
            graded.Count == 0 ? null : Math.Round(graded.Average(a => a.BestScorePercent!.Value), 1),
            lastActivity,
            running && (behind > 0 || failed > 0));
    }

    public static LearningPathDetailDto ToDetail(LearningPath path, bool forStudent) =>
        new(
            ToSummary(path),
            path.Description,
            path.Rationale,
            path.Stages.Where(s => !s.IsDeleted).OrderBy(s => s.OrderIndex).Select(stage => new LearningStageDto(
                stage.StageId,
                stage.OrderIndex,
                stage.CurriculumNodeId,
                stage.Title,
                stage.ChapterName,
                stage.Strategy,
                LearningPathPlanner.StrategyLabel(stage.Strategy),
                stage.BaselinePercent,
                stage.BaselineQuestionCount,
                stage.StrategyReason,
                stage.PreTestPercent,
                stage.PreTestQuestionCount,
                stage.AdjustedByPreTest,
                stage.RemedialCount,
                stage.Sessions.Where(s => !s.IsDeleted).OrderBy(s => s.OrderIndex).Select(session => new LearningSessionDto(
                    session.SessionId,
                    session.OrderIndex,
                    session.WeekIndex,
                    session.ScheduledDate,
                    session.Minutes,
                    session.Title,
                    session.Goal,
                    session.Activities.Where(a => !a.IsDeleted).OrderBy(a => a.OrderIndex).Select(a => ToActivity(a, forStudent)).ToList()))
                    .ToList()))
                .ToList());

    public static LearningActivityDto ToActivity(LearningPathActivity a, bool forStudent) =>
        new(
            a.ActivityId,
            a.OrderIndex,
            a.Kind,
            a.Title,
            a.Instructions,
            a.TargetLevel?.ToString(),
            a.EstimatedMinutes,
            a.RequestedItemCount,
            a.MissingItemCount,
            a.PassThresholdPercent,
            a.MaxAttempts,
            a.HintsAllowed,
            a.CanTestOut,
            a.XpReward,
            a.ContentSource,
            a.Status,
            a.AttemptCount,
            a.BestScorePercent,
            a.LastScorePercent,
            a.Passed,
            a.CompletedAt,
            ProjectContent(a, forStudent),
            a.IsChallenge);

    /// <summary>Teacher: full content. Student: nothing while locked, no answers until the activity is finished.</summary>
    public static object ProjectContent(LearningPathActivity activity, bool forStudent)
    {
        var full = JsonNode.Parse(string.IsNullOrWhiteSpace(activity.ContentJson) ? "{}" : activity.ContentJson)
                   ?? new JsonObject();
        if (!forStudent || LearningProgressEngine.IsFinished(activity))
            return full;
        if (activity.Status == LearningActivityStatuses.Locked)
            return new JsonObject();

        switch (activity.Kind)
        {
            case LearningActivityKinds.Matching:
            {
                var content = LearningContentJson.Deserialize<MatchingContent>(activity.ContentJson) ?? new MatchingContent([]);
                var seed = activity.ActivityId.ToString("N");
                var rounds = LearningContentBuilder.MatchingRounds(content.Pairs.Count);
                var paired = content.Pairs.Select((p, i) => (Pair: p, Round: rounds[i])).ToList();
                return new
                {
                    left = paired.Select(x => new { id = x.Pair.LeftId, text = x.Pair.Left, round = x.Round }).ToList(),
                    // Shuffled inside each round only, so a round shows exactly its own answers.
                    right = paired
                        .OrderBy(x => x.Round)
                        .ThenBy(x => LearningContentBuilder.StableHash(seed, x.Pair.RightId))
                        .Select(x => new { id = x.Pair.RightId, text = x.Pair.Right, round = x.Round })
                        .ToList()
                };
            }
            case LearningActivityKinds.Quiz or LearningActivityKinds.Checkpoint or LearningActivityKinds.FinalTest
                or LearningActivityKinds.PreTest:
            {
                var content = LearningContentJson.Deserialize<QuizContent>(activity.ContentJson) ?? new QuizContent([]);
                var (left, right) = activity.Kind == LearningActivityKinds.Quiz
                    ? MatchingFromQuiz(content, activity.ActivityId)
                    : (null, null);
                return new
                {
                    left,
                    right,
                    questions = content.Questions.Select(q => new
                    {
                        id = q.Id,
                        type = q.Type,
                        level = q.Level.ToString(),
                        content = q.Content,
                        options = q.Options.Select(o => new { id = o.Id, content = o.Content }).ToList(),
                        hints = q.Hints.Take(activity.HintsAllowed).ToList()
                    }).ToList()
                };
            }
            default:
                return full;
        }
    }

    /// <summary>
    /// "Nối câu" for a practice quiz: each question stem on the left, the right column holds the correct option of every
    /// question (or the teacher's short <see cref="QuizQuestion.MatchText"/>), shuffled inside each round of at most 6 pairs. A match (questionId, optionId)
    /// is graded as that answer. Only when every question is a single-answer MCQ, otherwise the game would not make sense.
    /// </summary>
    public static (IReadOnlyList<object>? Left, IReadOnlyList<object>? Right) MatchingFromQuiz(QuizContent content, Guid activityId)
    {
        var questions = content.Questions;
        if (questions.Count < 2
            || questions.Any(q => !string.Equals(q.Type, "MCQ", StringComparison.OrdinalIgnoreCase) || q.Options.Count(o => o.IsCorrect) != 1))
            return (null, null);
        var answers = questions
            .Select(q => (Option: q.Options.First(o => o.IsCorrect), Text: MatchTextOf(q)))
            .ToList();
        // Two questions with the same answer text would make the pairing ambiguous.
        if (answers.Select(a => a.Text).Distinct(StringComparer.OrdinalIgnoreCase).Count() != answers.Count)
            return (null, null);
        var seed = activityId.ToString("N");
        var rounds = LearningContentBuilder.MatchingRounds(questions.Count);
        return (
            questions.Select((q, i) => (object)new { id = q.Id, text = q.Content, round = rounds[i] }).ToList(),
            answers.Select((a, i) => (Answer: a, Round: rounds[i]))
                .OrderBy(x => x.Round)
                .ThenBy(x => LearningContentBuilder.StableHash(seed, x.Answer.Option.Id))
                .Select(x => (object)new { id = x.Answer.Option.Id, text = x.Answer.Text, round = x.Round })
                .ToList());
    }

    /// <summary>Right-hand text of a question in the matching game.</summary>
    public static string MatchTextOf(QuizQuestion question) =>
        string.IsNullOrWhiteSpace(question.MatchText)
            ? question.Options.First(o => o.IsCorrect).Content.Trim()
            : question.MatchText.Trim();
}
