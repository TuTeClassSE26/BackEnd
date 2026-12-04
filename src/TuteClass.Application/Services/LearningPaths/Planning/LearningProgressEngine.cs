using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.LearningPaths.Planning;

/// <summary>
/// Unlock rules (pure, operates on the loaded path tree):
/// <list type="bullet">
/// <item>Activities unlock strictly in <see cref="LearningPathActivity.OrderIndex"/> order: the first unfinished one is AVAILABLE, later ones LOCKED.</item>
/// <item>A gated activity (threshold &gt; 0) is finished when passed, or when its attempts run out (Passed = false, teacher sees it).</item>
/// <item>A passed test-out checkpoint SKIPS the remaining activities of its stage, except its challenge sets.</item>
/// <item>When every activity is finished the path becomes COMPLETED.</item>
/// </list>
/// </summary>
public static class LearningProgressEngine
{
    public static IReadOnlyList<LearningPathActivity> OrderedActivities(LearningPath path) =>
        path.Stages
            .Where(s => !s.IsDeleted)
            .SelectMany(s => s.Sessions.Where(x => !x.IsDeleted))
            .SelectMany(x => x.Activities.Where(a => !a.IsDeleted))
            .OrderBy(a => a.OrderIndex)
            .ToList();

    public static bool IsFinished(LearningPathActivity activity) =>
        activity.Status is LearningActivityStatuses.Completed or LearningActivityStatuses.Skipped;

    /// <summary>Applies one graded attempt to <paramref name="activity"/> and refreshes the whole path.</summary>
    public static void RecordAttempt(LearningPath path, LearningPathActivity activity, decimal scorePercent, string resultJson, DateTime nowUtc)
    {
        if (activity.Status != LearningActivityStatuses.Available)
            throw new InvalidOperationException("Hoạt động này chưa mở hoặc đã hoàn thành.");

        activity.AttemptCount++;
        activity.LastScorePercent = scorePercent;
        activity.BestScorePercent = Math.Max(activity.BestScorePercent ?? 0m, scorePercent);
        activity.LastResultJson = resultJson;
        activity.UpdatedAt = nowUtc;

        var gated = activity.PassThresholdPercent > 0m;
        var passed = !gated || scorePercent >= activity.PassThresholdPercent;
        if (passed || activity.AttemptCount >= Math.Max(1, activity.MaxAttempts))
        {
            activity.Status = LearningActivityStatuses.Completed;
            activity.Passed = passed;
            activity.CompletedAt = nowUtc;
        }

        if (passed && activity.CanTestOut)
            SkipRestOfStage(path, activity, nowUtc);

        Refresh(path, nowUtc);
    }

    /// <summary>Recomputes AVAILABLE / LOCKED and the path status. Safe to call any time.</summary>
    public static void Refresh(LearningPath path, DateTime nowUtc)
    {
        var activities = OrderedActivities(path);
        var opened = false;
        foreach (var activity in activities)
        {
            if (IsFinished(activity))
                continue;
            activity.Status = opened ? LearningActivityStatuses.Locked : LearningActivityStatuses.Available;
            opened = true;
        }

        if (!opened && activities.Count > 0 && path.Status == LearningPathStatuses.Published)
        {
            path.Status = LearningPathStatuses.Completed;
            path.CompletedAt = nowUtc;
        }
    }

    private static void SkipRestOfStage(LearningPath path, LearningPathActivity passed, DateTime nowUtc)
    {
        var stage = path.Stages.First(s => s.Sessions.Any(x => x.SessionId == passed.SessionId));
        foreach (var other in stage.Sessions.SelectMany(x => x.Activities))
        {
            if (other.ActivityId == passed.ActivityId || IsFinished(other) || other.OrderIndex < passed.OrderIndex
                || other.IsChallenge)
                continue;
            other.Status = LearningActivityStatuses.Skipped;
            other.CompletedAt = nowUtc;
        }
    }
}
