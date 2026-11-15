using Microsoft.Extensions.Logging;
using TuteClass.Application.Services.LearningPaths.Content;
using TuteClass.Application.Services.LearningPaths.Planning;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.LearningPaths;

public sealed partial class LearningPathService
{
    /// <summary>
    /// After the pre-test: store the per-lesson result and, for every lesson with ≥ 3 pre-test questions whose
    /// classification changed and that the student has not started, rebuild its sessions with the new strategy.
    /// Session count and dates stay the same (the calendar the teacher agreed to does not move).
    /// </summary>
    private async Task<IReadOnlyList<string>> ApplyPreTestAsync(
        LearningPath path, GradeResult grade, CancellationToken cancellationToken)
    {
        var mastery = LearningPathAdaptation.MasteryByLesson(grade.Items);
        var lessonStages = path.Stages
            .Where(s => !s.IsDeleted && StageStrategies.IsLesson(s.Strategy) && s.CurriculumNodeId.HasValue)
            .OrderBy(s => s.OrderIndex)
            .ToList();

        var toRebuild = new List<(LearningPathStage Stage, LessonClassification Class)>();
        foreach (var stage in lessonStages)
        {
            mastery.TryGetValue(stage.CurriculumNodeId!.Value, out var m);
            stage.PreTestPercent = m?.Overall.Percent;
            stage.PreTestQuestionCount = m?.Overall.Count ?? 0;
            if (m is null || m.Overall.Count < LearningPathAdaptation.MinPreTestQuestions)
                continue;

            var classification = LearningPathPlanner.ClassifyLesson(m, path.LearnerTier, path.Goal);
            var activities = stage.Sessions.Where(x => !x.IsDeleted).SelectMany(x => x.Activities).Where(a => !a.IsDeleted);
            if (classification.Strategy != stage.Strategy && activities.All(IsUntouched))
                toRebuild.Add((stage, classification));
        }

        if (toRebuild.Count == 0)
            return [];

        var context = await LoadPlanningContextAsync(path, cancellationToken);
        var changes = new List<string>();
        var now = DateTime.UtcNow;
        foreach (var (stage, classification) in toRebuild)
        {
            if (!context.Lessons.TryGetValue(stage.CurriculumNodeId!.Value, out var lesson))
                continue;

            var sessions = stage.Sessions.Where(x => !x.IsDeleted).OrderBy(x => x.OrderIndex).ToList();
            foreach (var old in sessions.SelectMany(x => x.Activities).Where(a => !a.IsDeleted))
            {
                old.IsDeleted = true;
                old.DeletedAt = now;
            }

            context.Used = UsedQuestionIds(path);
            for (var i = 0; i < sessions.Count; i++)
            {
                var planned = LearningPathPlanner.BuildLessonSession(lesson, classification.Strategy, i, sessions.Count, sessions[i].Minutes);
                AddActivities(path, sessions[i], planned, lesson, context);
                sessions[i].Goal = LearningPathPlanner.SessionGoal(classification.Strategy, lesson.Name);
            }

            var before = stage.Strategy;
            stage.Strategy = classification.Strategy;
            stage.StrategyReason = Clip($"Sau kiểm tra đầu vào: {classification.Reason}", 500);
            stage.AdjustedByPreTest = true;
            changes.Add(
                $"Bài \"{stage.Title}\": {LearningPathPlanner.StrategyLabel(before)} → "
                + $"{LearningPathPlanner.StrategyLabel(classification.Strategy)} ({classification.Reason}).");
        }

        logger.LogInformation(
            "Learning path re-planned after pre-test: PathId={PathId}, Changed={Changed}", path.LearningPathId, changes.Count);
        return changes;
    }

    /// <summary>
    /// A lesson checkpoint ran out of attempts without passing: insert one remedial session right after it
    /// (review → easier quiz → new checkpoint) and tell the teacher. Second failure only notifies.
    /// </summary>
    private async Task<IReadOnlyList<string>> HandleFailedCheckpointAsync(
        LearningPath path, LearningPathActivity failed, DateTime now, CancellationToken cancellationToken)
    {
        var stage = path.Stages.First(s => s.Sessions.Any(x => x.SessionId == failed.SessionId));
        if (!StageStrategies.IsLesson(stage.Strategy) || stage.CurriculumNodeId is not Guid lessonId)
            return [];

        var score = failed.BestScorePercent ?? 0m;
        if (stage.RemedialCount >= LearningPathAdaptation.MaxRemedialPerStage)
        {
            await NotifyTeacherAsync(
                path, NotificationEventTypes.LearningPathNeedsSupport,
                $"learning_path.needs_support:{failed.ActivityId:D}",
                "Học sinh cần hỗ trợ",
                $"Bài \"{stage.Title}\": học sinh vẫn chưa đạt sau buổi bổ sung (tốt nhất {score:0.#}%). Thầy/cô nên hỗ trợ trực tiếp.",
                cancellationToken);
            return [];
        }

        var context = await LoadPlanningContextAsync(path, cancellationToken);
        if (!context.Lessons.TryGetValue(lessonId, out var lesson))
            return [];

        var failedSession = stage.Sessions.First(x => x.SessionId == failed.SessionId);
        var date = failedSession.ScheduledDate.AddDays(1);
        var session = new LearningPathSession
        {
            StageId = stage.StageId,
            OrderIndex = failedSession.OrderIndex,
            WeekIndex = (date.DayNumber - path.StartDate.DayNumber) / 7 + 1,
            ScheduledDate = date,
            Minutes = path.SessionMinutes,
            Title = Clip($"Buổi bổ sung: {lesson.Name}", 300)!,
            Goal = "Ôn lại phần còn yếu rồi kiểm tra lại với câu hỏi mới",
            CreatedAt = now
        };
        AddActivities(
            path, session, LearningPathPlanner.BuildRemedialSession(lesson, stage.Strategy, path.SessionMinutes), lesson, context);
        stage.Sessions.Add(session);
        stage.RemedialCount++;

        await NotifyTeacherAsync(
            path, NotificationEventTypes.LearningPathNeedsSupport,
            $"learning_path.needs_support:{failed.ActivityId:D}",
            "Học sinh chưa đạt checkpoint",
            $"Bài \"{stage.Title}\": học sinh chưa đạt checkpoint (tốt nhất {score:0.#}%, cần {failed.PassThresholdPercent:0.#}%). "
            + "Hệ thống đã thêm một buổi bổ sung.",
            cancellationToken);

        return [$"Đã thêm buổi bổ sung cho bài \"{stage.Title}\" vì chưa đạt checkpoint ({score:0.#}%)."];
    }

    private async Task NotifyTeacherAsync(
        LearningPath path, string eventType, string operationKey, string title, string summary,
        CancellationToken cancellationToken)
    {
        if (await GetTeacherUserIdAsync(path, cancellationToken) is Guid teacherUserId)
            await NotifyAsync(eventType, operationKey, title, summary, path, [teacherUserId], cancellationToken);
    }
}
