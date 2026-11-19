using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.LearningPaths.Content;
using TuteClass.Application.Services.LearningPaths.Models;
using TuteClass.Application.Services.LearningPaths.Planning;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.LearningPaths;

/// <summary>
/// Question bank for an activity. The bank is every MCQ / TRUE_FALSE question of the teacher's published assignments
/// that is tagged with a knowledge node of the lesson (tests: of every lesson in the path).
/// <list type="bullet">
/// <item>Auto-fill: only the missing slots, level by level following the activity blueprint, never a question already in
/// the path, preferring questions the student has not seen (see <see cref="LearningContentBuilder.PickQuestions"/>).</item>
/// <item>Manual: the teacher lists the fitting questions with their flags and adds the ones they want.</item>
/// </list>
/// </summary>
public sealed partial class LearningPathService
{
    public async Task<ActivityBankDto> GetActivityBankAsync(Guid activityId, CancellationToken cancellationToken = default)
    {
        var (path, activity) = await LoadEditableActivityAsync(activityId, cancellationToken);
        if (!LearningActivityKinds.UsesQuestions(activity.Kind))
            throw new BadRequestException("Hoạt động này không dùng câu hỏi trong kho.");

        var context = await LoadPlanningContextAsync(path, cancellationToken);
        var lesson = LessonOf(path, activity, context);
        var knowledgeNames = lesson.Knowledge.ToDictionary(k => k.NodeId, k => k.Name);
        var content = LearningContentJson.Deserialize<QuizContent>(activity.ContentJson) ?? new QuizContent([]);
        var inActivity = content.Questions.Select(q => q.SourceQuestionId).ToHashSet();

        var questions = context.Candidates
            .Where(c => knowledgeNames.ContainsKey(c.KnowledgeNodeId) && LearningContentBuilder.IsUsable(c))
            .Select(c => new BankQuestionPickDto(
                c.QuestionId,
                c.KnowledgeNodeId,
                knowledgeNames.GetValueOrDefault(c.KnowledgeNodeId),
                c.Level.ToString(),
                c.Type.ToUpperInvariant(),
                c.Content,
                c.Options.Select(o => new BankOptionDto(o.Id, o.Content, o.IsCorrect)).ToList(),
                inActivity.Contains(c.QuestionId),
                !inActivity.Contains(c.QuestionId) && context.Used.Contains(c.QuestionId),
                c.SeenByStudent))
            .OrderBy(q => q.InActivity ? 1 : 0)
            .ThenBy(q => q.UsedElsewhereInPath ? 1 : 0)
            .ThenBy(q => q.SeenByStudent ? 1 : 0)
            .ThenBy(q => q.Level)
            .ToList();

        return new ActivityBankDto(
            activity.ActivityId,
            activity.RequestedItemCount,
            activity.MissingItemCount,
            WantedLevels(path, activity).ToDictionary(kv => kv.Key.ToString(), kv => kv.Value),
            content.Questions.GroupBy(q => q.Level).ToDictionary(g => g.Key.ToString(), g => g.Count()),
            questions);
    }

    /// <summary>Adds the chosen bank questions. The activity grows when the teacher adds more than it asked for.</summary>
    public async Task<LearningPathDetailDto> AddBankQuestionsAsync(
        Guid activityId, IReadOnlyList<Guid> bankQuestionIds, CancellationToken cancellationToken = default)
    {
        if (bankQuestionIds is not { Count: > 0 })
            throw new BadRequestException("Chọn ít nhất một câu hỏi.");
        var (path, activity) = await LoadEditableActivityAsync(activityId, cancellationToken);
        if (!LearningActivityKinds.UsesQuestions(activity.Kind))
            throw new BadRequestException("Hoạt động này không dùng câu hỏi trong kho.");

        var context = await LoadPlanningContextAsync(path, cancellationToken);
        var allowed = LessonOf(path, activity, context).Knowledge.Select(k => k.NodeId).ToHashSet();
        var byId = context.Candidates
            .Where(c => allowed.Contains(c.KnowledgeNodeId) && LearningContentBuilder.IsUsable(c))
            .ToDictionary(c => c.QuestionId);
        var content = LearningContentJson.Deserialize<QuizContent>(activity.ContentJson) ?? new QuizContent([]);
        var inActivity = content.Questions.Select(q => q.SourceQuestionId).ToHashSet();

        var added = new List<QuizQuestion>();
        foreach (var id in bankQuestionIds.Distinct())
        {
            if (!byId.TryGetValue(id, out var candidate))
                throw new BadRequestException("Có câu hỏi không thuộc kiến thức của bài này.");
            if (inActivity.Contains(id))
                continue;
            added.Add(LearningContentBuilder.ToQuiz(candidate, context.LessonOfKnowledge));
        }

        var questions = content.Questions.Concat(added).ToList();
        if (questions.Count > LearningPathPlanner.MaxItemsPerActivity)
            throw new BadRequestException($"Mỗi hoạt động có tối đa {LearningPathPlanner.MaxItemsPerActivity} câu.");

        activity.ContentJson = LearningContentJson.Serialize(new QuizContent(questions));
        activity.RequestedItemCount = Math.Max(activity.RequestedItemCount, questions.Count);
        activity.MissingItemCount = Math.Max(0, activity.RequestedItemCount - questions.Count);
        activity.ContentSource = LearningContentSources.Teacher;
        Touch(path, activity);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return LearningPathMapping.ToDetail(path, forStudent: false);
    }

    public async Task<BankFillResultDto> FillActivityFromBankAsync(Guid activityId, CancellationToken cancellationToken = default)
    {
        var (path, activity) = await LoadEditableActivityAsync(activityId, cancellationToken);
        if (!LearningActivityKinds.UsesQuestions(activity.Kind))
            throw new BadRequestException("Hoạt động này không dùng câu hỏi trong kho.");
        var context = await LoadPlanningContextAsync(path, cancellationToken);
        var added = FillFromBank(path, activity, context);
        if (added > 0)
        {
            Touch(path, activity);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return new BankFillResultDto(added > 0 ? 1 : 0, added, activity.MissingItemCount, LearningPathMapping.ToDetail(path, forStudent: false));
    }

    /// <summary>Fills the missing slots of every untouched question activity of the path, in path order.</summary>
    public async Task<BankFillResultDto> FillPathFromBankAsync(Guid learningPathId, CancellationToken cancellationToken = default)
    {
        var path = await LoadForTeacherAsync(learningPathId, cancellationToken);
        if (path.Status is not (LearningPathStatuses.Draft or LearningPathStatuses.Published))
            throw new BadRequestException("Lộ trình đã kết thúc, không sửa được.");

        var targets = LearningProgressEngine.OrderedActivities(path)
            .Where(a => LearningActivityKinds.UsesQuestions(a.Kind) && a.MissingItemCount > 0 && IsUntouched(a))
            .ToList();
        var context = targets.Count == 0 ? null : await LoadPlanningContextAsync(path, cancellationToken);
        var updated = 0;
        var added = 0;
        foreach (var activity in targets)
        {
            var count = FillFromBank(path, activity, context!);
            if (count == 0)
                continue;
            updated++;
            added += count;
            Touch(path, activity);
        }

        if (updated > 0)
            await unitOfWork.SaveChangesAsync(cancellationToken);
        var stillMissing = LearningProgressEngine.OrderedActivities(path)
            .Where(a => LearningActivityKinds.UsesQuestions(a.Kind))
            .Sum(a => a.MissingItemCount);
        return new BankFillResultDto(updated, added, stillMissing, LearningPathMapping.ToDetail(path, forStudent: false));
    }

    /// <summary>Picks bank questions for the levels the activity still lacks. Returns how many were added.</summary>
    private static int FillFromBank(LearningPath path, LearningPathActivity activity, PlanningContext context)
    {
        if (activity.MissingItemCount <= 0)
            return 0;
        var content = LearningContentJson.Deserialize<QuizContent>(activity.ContentJson) ?? new QuizContent([]);
        var wanted = WantedLevels(path, activity);
        var current = content.Questions.GroupBy(q => q.Level).ToDictionary(g => g.Key, g => g.Count());

        var need = wanted.ToDictionary(kv => kv.Key, kv => Math.Max(0, kv.Value - current.GetValueOrDefault(kv.Key)));
        var rest = activity.MissingItemCount - need.Values.Sum();
        if (rest > 0)
        {
            var level = activity.TargetLevel ?? CognitiveLevel.Understand;
            need[level] = need.GetValueOrDefault(level) + rest;
        }
        else if (rest < 0)
        {
            // The teacher shrank the activity: take the extra off the levels that are furthest ahead.
            foreach (var level in need.OrderBy(kv => kv.Value).Select(kv => kv.Key).ToList())
            {
                var cut = Math.Min(need[level], -rest);
                need[level] -= cut;
                rest += cut;
                if (rest == 0)
                    break;
            }
        }

        var inActivity = content.Questions.Select(q => q.SourceQuestionId).ToHashSet();
        var pool = context.Candidates.Where(c => !inActivity.Contains(c.QuestionId)).ToList();
        var (picked, _) = LearningContentBuilder.PickQuestions(
            pool, LessonOf(path, activity, context), context.LessonOfKnowledge,
            need.Where(kv => kv.Value > 0).ToDictionary(kv => kv.Key, kv => kv.Value),
            context.Used, $"{context.Seed}:fill:{activity.ActivityId:N}:{content.Questions.Count}",
            allowReuse: activity.Kind == LearningActivityKinds.FinalTest);
        if (picked.Count == 0)
            return 0;

        var questions = content.Questions.Concat(picked).ToList();
        activity.ContentJson = LearningContentJson.Serialize(new QuizContent(questions));
        activity.MissingItemCount = Math.Max(0, activity.RequestedItemCount - questions.Count);
        return picked.Count;
    }

    /// <summary>Questions per level the activity should hold: its planned blueprint scaled to its current size.</summary>
    private static IReadOnlyDictionary<CognitiveLevel, int> WantedLevels(LearningPath path, LearningPathActivity activity)
    {
        var size = activity.RequestedItemCount;
        switch (activity.Kind)
        {
            case LearningActivityKinds.Quiz:
                return new Dictionary<CognitiveLevel, int> { [activity.TargetLevel ?? CognitiveLevel.Understand] = size };
            case LearningActivityKinds.Checkpoint:
            {
                var stage = StageOf(path, activity);
                var mix = LearningPathPlanner.Profiles.TryGetValue(stage.Strategy, out var profile)
                    ? profile.CheckpointMixPercent
                    : LearningPathPlanner.FinalTestMixPercent;
                return LearningPathPlanner.Distribute(size, mix);
            }
            default:
                return LearningPathPlanner.Distribute(size, LearningPathPlanner.FinalTestMixPercent);
        }
    }

    private static PlannerLesson LessonOf(LearningPath path, LearningPathActivity activity, PlanningContext context)
    {
        var stage = StageOf(path, activity);
        return stage.CurriculumNodeId is Guid id && context.Lessons.TryGetValue(id, out var lesson) ? lesson : context.AllKnowledge;
    }

    /// <summary>
    /// What stops a path from going to the student: tests (pre-test, checkpoints, final test) must be complete and every
    /// question activity needs at least one question, otherwise the student "passes" an empty test and the report has
    /// nothing to compare.
    /// </summary>
    public static IReadOnlyList<string> PublishBlockers(LearningPath path) =>
        LearningProgressEngine.OrderedActivities(path)
            .Where(a => LearningActivityKinds.UsesQuestions(a.Kind))
            .Select(a => (Activity: a, Count: LearningContentJson.Deserialize<QuizContent>(a.ContentJson)?.Questions.Count ?? 0))
            .Where(x => x.Count == 0 || (x.Activity.Kind != LearningActivityKinds.Quiz && x.Activity.MissingItemCount > 0))
            .Select(x => x.Count == 0
                ? $"\"{x.Activity.Title}\" chưa có câu hỏi"
                : $"\"{x.Activity.Title}\" còn thiếu {x.Activity.MissingItemCount} câu")
            .ToList();

    /// <summary>Practice activities with nothing in them (no knowledge to build cards/pairs from) are dropped on publish.</summary>
    private static int DropEmptyPractice(LearningPath path, DateTime nowUtc)
    {
        var dropped = 0;
        foreach (var activity in LearningProgressEngine.OrderedActivities(path))
        {
            var empty = activity.Kind switch
            {
                LearningActivityKinds.Flashcard => (LearningContentJson.Deserialize<FlashcardContent>(activity.ContentJson)?.Cards.Count ?? 0) == 0,
                LearningActivityKinds.Matching => (LearningContentJson.Deserialize<MatchingContent>(activity.ContentJson)?.Pairs.Count ?? 0) == 0,
                _ => false
            };
            if (!empty)
                continue;
            activity.IsDeleted = true;
            activity.DeletedAt = nowUtc;
            dropped++;
        }

        return dropped;
    }
}
