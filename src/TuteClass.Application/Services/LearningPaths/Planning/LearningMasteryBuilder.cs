using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.LearningPaths.Planning;

/// <summary>
/// Turns the per-question inputs that <c>StudentAssessmentService</c> already builds into lesson × cognitive-level
/// tallies. Same inclusion rule as <see cref="StudentAssessmentCalculator"/>: only tag-confirmed, score-ready questions,
/// blank answers excluded from the denominator.
/// </summary>
public static class LearningMasteryBuilder
{
    public static IReadOnlyDictionary<Guid, LessonMastery> ByLesson(IEnumerable<AssessmentQuestionInput> questions)
    {
        var overall = new Dictionary<Guid, LevelTally>();
        var byLevel = new Dictionary<Guid, Dictionary<CognitiveLevel, LevelTally>>();

        foreach (var q in questions)
        {
            if (!q.IncludeInMastery || !q.IsAttempted || q.LessonNodeId is not Guid lessonId || q.MaxScore <= 0)
                continue;

            var earned = Math.Clamp(q.EarnedScore ?? 0m, 0m, q.MaxScore);
            overall[lessonId] = (overall.GetValueOrDefault(lessonId) ?? LevelTally.Empty).Add(earned, q.MaxScore);

            if (q.CognitiveLevel is not CognitiveLevel level)
                continue;
            if (!byLevel.TryGetValue(lessonId, out var levels))
                byLevel[lessonId] = levels = new Dictionary<CognitiveLevel, LevelTally>();
            levels[level] = (levels.GetValueOrDefault(level) ?? LevelTally.Empty).Add(earned, q.MaxScore);
        }

        return overall.ToDictionary(
            kv => kv.Key,
            kv => new LessonMastery(
                kv.Key,
                kv.Value,
                byLevel.TryGetValue(kv.Key, out var levels)
                    ? levels
                    : new Dictionary<CognitiveLevel, LevelTally>()));
    }
}
