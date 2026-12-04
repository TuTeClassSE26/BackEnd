using TuteClass.Application.Services.LearningPaths.Content;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.LearningPaths.Planning;

/// <summary>Pure helpers used when a path changes after it was built (pre-test re-plan, remedial insert, AI top-up).</summary>
public static class LearningPathAdaptation
{
    /// <summary>Minimum pre-test questions on a lesson before its strategy may be changed.</summary>
    public const int MinPreTestQuestions = LearningPathPlanner.MinQuestionsForLabel;

    /// <summary>Remedial sessions allowed per stage.</summary>
    public const int MaxRemedialPerStage = 1;

    /// <summary>Per-lesson × level tallies from graded quiz items (every item weighs 1).</summary>
    public static IReadOnlyDictionary<Guid, LessonMastery> MasteryByLesson(IEnumerable<GradedItem> items)
    {
        var overall = new Dictionary<Guid, LevelTally>();
        var byLevel = new Dictionary<Guid, Dictionary<CognitiveLevel, LevelTally>>();
        foreach (var item in items)
        {
            if (item.LessonNodeId is not Guid lessonId)
                continue;
            overall[lessonId] = (overall.GetValueOrDefault(lessonId) ?? LevelTally.Empty).Add(item.Earned, 1m);
            if (item.Level is not CognitiveLevel level)
                continue;
            if (!byLevel.TryGetValue(lessonId, out var levels))
                byLevel[lessonId] = levels = new Dictionary<CognitiveLevel, LevelTally>();
            levels[level] = (levels.GetValueOrDefault(level) ?? LevelTally.Empty).Add(item.Earned, 1m);
        }

        return overall.ToDictionary(
            kv => kv.Key,
            kv => new LessonMastery(
                kv.Key, kv.Value,
                byLevel.TryGetValue(kv.Key, out var levels) ? levels : new Dictionary<CognitiveLevel, LevelTally>()));
    }

    /// <summary>
    /// Re-assigns global 1-based OrderIndex to sessions and activities. Sessions sort by
    /// (stage order, session order, date) so an inserted session that reuses its predecessor's order and a later date
    /// lands right after it; activities sort by (session, own order).
    /// </summary>
    public static void Renumber(LearningPath path)
    {
        var sessions = path.Stages
            .Where(s => !s.IsDeleted)
            .OrderBy(s => s.OrderIndex)
            .SelectMany(stage => stage.Sessions
                .Where(x => !x.IsDeleted)
                .OrderBy(x => x.OrderIndex)
                .ThenBy(x => x.ScheduledDate)
                .ThenBy(x => x.CreatedAt))
            .ToList();

        var activityOrder = 0;
        for (var i = 0; i < sessions.Count; i++)
        {
            sessions[i].OrderIndex = i + 1;
            foreach (var activity in sessions[i].Activities.Where(a => !a.IsDeleted).OrderBy(a => a.OrderIndex).ThenBy(a => a.CreatedAt))
                activity.OrderIndex = ++activityOrder;
        }
    }

    /// <summary>Planned level counts of a question activity (same formula as the planner).</summary>
    public static IReadOnlyDictionary<CognitiveLevel, int> PlannedLevelCounts(
        LearningPathActivity activity, string stageStrategy, bool advancedTests = false)
    {
        if (activity.TargetLevel is CognitiveLevel level)
            return new Dictionary<CognitiveLevel, int> { [level] = activity.RequestedItemCount };

        var mix = activity.Kind is LearningActivityKinds.FinalTest or LearningActivityKinds.PreTest
                  || !LearningPathPlanner.Profiles.TryGetValue(stageStrategy, out var profile)
            ? LearningPathPlanner.TestMix(advancedTests)
            : profile.CheckpointMixPercent;
        return LearningPathPlanner.MixCounts(activity.EstimatedMinutes, mix);
    }

    /// <summary>How many questions per level are still missing, capped by <see cref="LearningPathActivity.MissingItemCount"/>.</summary>
    public static IReadOnlyDictionary<CognitiveLevel, int> MissingByLevel(
        LearningPathActivity activity, string stageStrategy, QuizContent content, bool advancedTests = false)
    {
        var planned = PlannedLevelCounts(activity, stageStrategy, advancedTests);
        var have = content.Questions.GroupBy(q => q.Level).ToDictionary(g => g.Key, g => g.Count());
        var budget = Math.Max(0, activity.RequestedItemCount - content.Questions.Count);
        var result = new Dictionary<CognitiveLevel, int>();
        foreach (var (level, count) in planned.OrderBy(kv => kv.Key))
        {
            var gap = Math.Min(budget, Math.Max(0, count - have.GetValueOrDefault(level)));
            if (gap <= 0)
                continue;
            result[level] = gap;
            budget -= gap;
        }

        // Adjacent-level fills can leave the per-level view balanced while the total is still short.
        if (budget > 0)
        {
            var fallback = activity.TargetLevel ?? planned.OrderByDescending(kv => kv.Value).Select(kv => kv.Key).FirstOrDefault(CognitiveLevel.Understand);
            result[fallback] = result.GetValueOrDefault(fallback) + budget;
        }

        return result;
    }
}

/// <summary>Leitner boxes 1–5 with intervals 1, 2, 4, 7, 14 days.</summary>
public static class LearningFlashcardScheduler
{
    public const int MaxBox = 5;
    private static readonly int[] IntervalDays = [1, 2, 4, 7, 14];

    public static int IntervalOf(int box) => IntervalDays[Math.Clamp(box, 1, MaxBox) - 1];

    /// <summary>State right after the flashcard activity: remembered cards start in box 2.</summary>
    public static (int Box, DateOnly Due) Initial(bool remembered, DateOnly today)
    {
        var box = remembered ? 2 : 1;
        return (box, today.AddDays(IntervalOf(box)));
    }

    /// <summary>Remembered → next box; forgotten → back to box 1.</summary>
    public static (int Box, DateOnly Due) Next(int box, bool remembered, DateOnly today)
    {
        var next = remembered ? Math.Min(MaxBox, box + 1) : 1;
        return (next, today.AddDays(IntervalOf(next)));
    }
}
