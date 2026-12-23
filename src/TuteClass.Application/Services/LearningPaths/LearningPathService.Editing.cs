using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.LearningPaths.Content;
using TuteClass.Application.Services.LearningPaths.Models;
using TuteClass.Application.Services.LearningPaths.Planning;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.LearningPaths;

/// <summary>Teacher edits. Only activities the student has not started can change, in DRAFT or PUBLISHED paths.</summary>
public sealed partial class LearningPathService
{
    public const int MaxFlashcardsPerActivity = 30;
    private const int MaxCardTextLength = 600;

    public async Task<LearningPathDetailDto> UpdateActivityAsync(
        Guid activityId, UpdateLearningActivityInput input, CancellationToken cancellationToken = default)
    {
        var (path, activity) = await LoadEditableActivityAsync(activityId, cancellationToken);

        if (input.Title is not null)
            activity.Title = Clip(input.Title, 300) ?? throw new BadRequestException("Tên hoạt động không được trống.");
        if (input.Instructions is not null)
            activity.Instructions = Clip(input.Instructions, 2000);
        if (input.PassThresholdPercent is { } threshold)
        {
            if (activity.Kind != LearningActivityKinds.Checkpoint)
                throw new BadRequestException("Chỉ checkpoint mới có ngưỡng qua.");
            if (threshold is < 1m or > 100m)
                throw new BadRequestException("Ngưỡng qua phải từ 1 đến 100%.");
            activity.PassThresholdPercent = threshold;
        }
        if (input.MaxAttempts is { } attempts)
        {
            if (attempts is < 1 or > 10)
                throw new BadRequestException("Số lần làm phải từ 1 đến 10.");
            if (activity.Kind is LearningActivityKinds.FinalTest or LearningActivityKinds.PreTest && attempts != 1)
                throw new BadRequestException("Bài kiểm tra đầu vào/tổng kết chỉ làm một lần.");
            activity.MaxAttempts = attempts;
        }
        if (input.HintsAllowed is { } hints)
        {
            if (hints is < 0 or > 5)
                throw new BadRequestException("Số gợi ý phải từ 0 đến 5.");
            activity.HintsAllowed = hints;
        }
        if (input.EstimatedMinutes is { } minutes)
        {
            if (minutes is < 1 or > LearningPathPlanner.MaxSessionMinutes)
                throw new BadRequestException("Thời lượng hoạt động không hợp lệ.");
            activity.EstimatedMinutes = minutes;
        }

        if (input.RequestedItemCount is { } requested)
        {
            if (!LearningActivityKinds.UsesQuestions(activity.Kind))
                throw new BadRequestException("Chỉ đổi số câu cho hoạt động có câu hỏi.");
            var have = LearningContentJson.Deserialize<QuizContent>(activity.ContentJson)?.Questions.Count ?? 0;
            if (requested < Math.Max(1, have) || requested > LearningPathPlanner.MaxItemsPerActivity)
                throw new BadRequestException(
                    $"Số câu phải từ {Math.Max(1, have)} đến {LearningPathPlanner.MaxItemsPerActivity} (bỏ bớt câu trước khi giảm).");
            activity.RequestedItemCount = requested;
            activity.MissingItemCount = requested - have;
        }

        Touch(path, activity);
        await SaveEditsAsync(cancellationToken);
        return LearningPathMapping.ToDetail(path, forStudent: false);
    }

    /// <summary>
    /// Removes <paramref name="questionIds"/> (quiz item ids; null/empty = all) and, when <paramref name="refill"/>,
    /// picks the same number of other bank questions at the same levels.
    /// </summary>
    public async Task<LearningPathDetailDto> ReplaceQuestionsAsync(
        Guid activityId, IReadOnlyList<Guid>? questionIds, bool refill, CancellationToken cancellationToken = default)
    {
        var (path, activity) = await LoadEditableActivityAsync(activityId, cancellationToken);
        if (!LearningActivityKinds.UsesQuestions(activity.Kind))
            throw new BadRequestException("Hoạt động này không có câu hỏi.");

        var content = LearningContentJson.Deserialize<QuizContent>(activity.ContentJson) ?? new QuizContent([]);
        var targets = questionIds is { Count: > 0 } ? questionIds.ToHashSet() : content.Questions.Select(q => q.Id).ToHashSet();
        if (targets.Any(id => content.Questions.All(q => q.Id != id)))
            throw new BadRequestException("Có câu hỏi không thuộc hoạt động này.");

        var removed = content.Questions.Where(q => targets.Contains(q.Id)).ToList();
        var kept = content.Questions.Where(q => !targets.Contains(q.Id)).ToList();
        var added = new List<QuizQuestion>();
        var missing = activity.MissingItemCount;

        if (refill && removed.Count > 0)
        {
            var context = await LoadPlanningContextAsync(path, cancellationToken);
            // Removed questions stay "used" so the teacher really gets different ones.
            foreach (var q in removed)
                context.Used.Add(q.SourceQuestionId);
            var stage = StageOf(path, activity);
            var lesson = stage.CurriculumNodeId is Guid id && context.Lessons.TryGetValue(id, out var l) ? l : context.AllKnowledge;
            var wanted = removed.GroupBy(q => q.Level).ToDictionary(g => g.Key, g => g.Count());
            var (picked, stillMissing) = LearningContentBuilder.PickQuestions(
                context.Candidates, lesson, context.LessonOfKnowledge, wanted, context.Used, context.Seed + ":replace:" + Guid.NewGuid().ToString("N"));
            added.AddRange(picked);
            missing += stillMissing;
        }
        else
        {
            missing += removed.Count;
        }

        if (path.Status == LearningPathStatuses.Published && kept.Count + added.Count == 0)
            throw new BadRequestException("Lộ trình đã công bố: nhiệm vụ phải còn ít nhất một câu hỏi.");

        activity.ContentJson = LearningContentJson.Serialize(new QuizContent([.. kept, .. added]));
        activity.MissingItemCount = Math.Max(0, Math.Min(missing, activity.RequestedItemCount));
        activity.ContentSource = LearningContentSources.Teacher;
        Touch(path, activity);
        await SaveEditsAsync(cancellationToken);
        return LearningPathMapping.ToDetail(path, forStudent: false);
    }

    public async Task<LearningPathDetailDto> SetFlashcardsAsync(
        Guid activityId, IReadOnlyList<FlashcardInput> cards, CancellationToken cancellationToken = default)
    {
        var (path, activity) = await LoadEditableActivityAsync(activityId, cancellationToken);
        if (activity.Kind != LearningActivityKinds.Flashcard)
            throw new BadRequestException("Chỉ sửa thẻ cho hoạt động flashcard.");
        if (cards is not { Count: > 0 } || cards.Count > MaxFlashcardsPerActivity)
            throw new BadRequestException($"Cần từ 1 đến {MaxFlashcardsPerActivity} thẻ.");

        var stage = StageOf(path, activity);
        HashSet<Guid>? allowed = null;
        if (stage.CurriculumNodeId is Guid lessonId)
        {
            var lessons = await LoadLessonsAsync(path.SubjectId, [lessonId], cancellationToken);
            allowed = lessons.SelectMany(l => l.Knowledge).Select(k => k.NodeId).ToHashSet();
        }

        var items = cards.Select((card, index) =>
        {
            var front = Clip(card.Front, MaxCardTextLength) ?? throw new BadRequestException($"Thẻ {index + 1} thiếu mặt trước.");
            var back = Clip(card.Back, MaxCardTextLength) ?? throw new BadRequestException($"Thẻ {index + 1} thiếu mặt sau.");
            if (card.KnowledgeNodeId is Guid node && allowed is not null && !allowed.Contains(node))
                throw new BadRequestException($"Thẻ {index + 1} gắn kiến thức không thuộc bài.");
            return new FlashcardItem(
                Guid.NewGuid(), card.KnowledgeNodeId, front, back,
                Clip(card.Example, MaxCardTextLength), Clip(card.CommonMistake, MaxCardTextLength), Clip(card.Hint, MaxCardTextLength),
                LearningContentBuilder.KeywordOf(back, card.Keyword), card.SourceCardId);
        }).ToList();

        activity.ContentJson = LearningContentJson.Serialize(new FlashcardContent(items));
        activity.RequestedItemCount = items.Count;
        activity.MissingItemCount = 0;
        activity.ContentSource = LearningContentSources.Teacher;
        Touch(path, activity);
        await SaveEditsAsync(cancellationToken);
        return LearningPathMapping.ToDetail(path, forStudent: false);
    }

    public async Task<LearningPathDetailDto> SetMatchingAsync(
        Guid activityId, IReadOnlyList<MatchingPairInput> pairs, CancellationToken cancellationToken = default)
    {
        var (path, activity) = await LoadEditableActivityAsync(activityId, cancellationToken);
        if (activity.Kind != LearningActivityKinds.Matching)
            throw new BadRequestException("Chỉ sửa cặp cho hoạt động nối câu.");
        if (pairs is not { Count: >= 2 } || pairs.Count > LearningPathPlanner.MaxItemsPerActivity)
            throw new BadRequestException($"Cần từ 2 đến {LearningPathPlanner.MaxItemsPerActivity} cặp.");

        var stage = StageOf(path, activity);
        HashSet<Guid>? allowed = null;
        if (stage.CurriculumNodeId is Guid lessonId)
        {
            var lessons = await LoadLessonsAsync(path.SubjectId, [lessonId], cancellationToken);
            allowed = lessons.SelectMany(l => l.Knowledge).Select(k => k.NodeId).ToHashSet();
        }

        // Right-hand texts must differ, otherwise the student cannot tell which one belongs to which term.
        var rights = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var items = pairs.Select((pair, index) =>
        {
            var left = Clip(pair.Left, MaxCardTextLength) ?? throw new BadRequestException($"Cặp {index + 1} thiếu vế trái.");
            var right = Clip(pair.Right, MaxCardTextLength) ?? throw new BadRequestException($"Cặp {index + 1} thiếu vế phải.");
            if (pair.KnowledgeNodeId is Guid node && allowed is not null && !allowed.Contains(node))
                throw new BadRequestException($"Cặp {index + 1} gắn kiến thức không thuộc bài.");
            if (!rights.Add(right))
                throw new BadRequestException($"Cặp {index + 1} có vế phải trùng với cặp khác.");
            return new MatchingPair(Guid.NewGuid(), Guid.NewGuid(), pair.KnowledgeNodeId, left, right, pair.SourceCardId);
        }).ToList();

        activity.ContentJson = LearningContentJson.Serialize(new MatchingContent(items));
        activity.RequestedItemCount = items.Count;
        activity.MissingItemCount = 0;
        activity.ContentSource = LearningContentSources.Teacher;
        Touch(path, activity);
        await SaveEditsAsync(cancellationToken);
        return LearningPathMapping.ToDetail(path, forStudent: false);
    }

    public const int MaxMatchTextLength = 200;

    public async Task<LearningPathDetailDto> SetQuestionMatchTextAsync(
        Guid activityId, Guid questionId, string? matchText, CancellationToken cancellationToken = default)
    {
        var (path, activity) = await LoadEditableActivityAsync(activityId, cancellationToken);
        if (!LearningActivityKinds.UsesQuestions(activity.Kind))
            throw new BadRequestException("Hoạt động này không có câu hỏi.");
        var content = LearningContentJson.Deserialize<QuizContent>(activity.ContentJson) ?? new QuizContent([]);
        var question = content.Questions.FirstOrDefault(q => q.Id == questionId)
                       ?? throw new BadRequestException("Câu hỏi không thuộc hoạt động này.");
        if (!string.Equals(question.Type, "MCQ", StringComparison.OrdinalIgnoreCase) || question.Options.Count(o => o.IsCorrect) != 1)
            throw new BadRequestException("Chỉ câu trắc nghiệm một đáp án đúng mới có đáp án ngắn để nối.");
        var text = string.IsNullOrWhiteSpace(matchText) ? null : matchText.Trim();
        if (text is { Length: > MaxMatchTextLength })
            throw new BadRequestException($"Đáp án ngắn tối đa {MaxMatchTextLength} ký tự.");

        // Same bank question elsewhere in the path (e.g. reused by the final test) gets the same text.
        var fromBank = question.Source != LearningContentSources.Ai;
        foreach (var other in LearningProgressEngine.OrderedActivities(path)
                     .Where(a => LearningActivityKinds.UsesQuestions(a.Kind) && (a.ActivityId == activity.ActivityId || IsUntouched(a))))
        {
            var otherContent = LearningContentJson.Deserialize<QuizContent>(other.ContentJson) ?? new QuizContent([]);
            var changed = false;
            var next = otherContent.Questions.Select(q =>
            {
                var same = q.Id == question.Id || (fromBank && q.Source != LearningContentSources.Ai && q.SourceQuestionId == question.SourceQuestionId);
                if (!same || q.MatchText == text)
                    return q;
                changed = true;
                return q with { MatchText = text };
            }).ToList();
            if (!changed)
                continue;
            other.ContentJson = LearningContentJson.Serialize(new QuizContent(next));
            Touch(path, other);
        }

        if (fromBank)
        {
            var bankQuestion = await learningPathRepository.GetTeacherBankQuestionAsync(path.TeacherId, question.SourceQuestionId, cancellationToken);
            // Only this column: the assignment's own content, version and snapshot stay as published.
            if (bankQuestion is not null)
                bankQuestion.MatchingText = text;
        }

        await SaveEditsAsync(cancellationToken);
        return LearningPathMapping.ToDetail(path, forStudent: false);
    }

    private async Task<(LearningPath Path, LearningPathActivity Activity)> LoadEditableActivityAsync(
        Guid activityId, CancellationToken cancellationToken)
    {
        // Inside a template scope the "path" is the template shown as a draft path; its activities are edited the same way.
        if (TemplateEdit.Value is { } scope)
        {
            var inTemplate = LearningProgressEngine.OrderedActivities(scope.Path).FirstOrDefault(a => a.ActivityId == activityId)
                             ?? throw new NotFoundException("LearningPathActivity", activityId);
            return (scope.Path, inTemplate);
        }

        var pathId = await learningPathRepository.GetPathIdOfActivityAsync(activityId, cancellationToken)
                     ?? throw new NotFoundException("LearningPathActivity", activityId);
        var path = await LoadForTeacherAsync(pathId, cancellationToken);
        if (path.Status is not (LearningPathStatuses.Draft or LearningPathStatuses.Published))
            throw new BadRequestException("Lộ trình đã kết thúc, không sửa được.");
        var activity = LearningProgressEngine.OrderedActivities(path).FirstOrDefault(a => a.ActivityId == activityId)
                       ?? throw new NotFoundException("LearningPathActivity", activityId);
        if (!IsUntouched(activity))
            throw new BadRequestException("Học sinh đã làm hoạt động này, không sửa được nữa.");
        return (path, activity);
    }

    private static LearningPathStage StageOf(LearningPath path, LearningPathActivity activity) =>
        path.Stages.First(s => s.Sessions.Any(x => x.SessionId == activity.SessionId));

    private static void Touch(LearningPath path, LearningPathActivity activity)
    {
        var now = DateTime.UtcNow;
        activity.UpdatedAt = now;
        path.UpdatedAt = now;
    }
}
