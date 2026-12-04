using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.LearningPaths.Content;
using TuteClass.Application.Services.LearningPaths.Models;
using TuteClass.Application.Services.LearningPaths.Planning;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.LearningPaths;

/// <summary>
/// AI enrichment. Every call is best effort, touches only activities nobody has started, and re-checks the AI output
/// (guardrail layer 2; layer 1 is in AI-Services). See LEARNING_PATH.md §8.
/// </summary>
public sealed partial class LearningPathService
{
    private const int MaxAiTextLength = 600;
    private const int MaxHintLength = 300;
    private const int MaxHintsPerQuestion = 3;
    private const int MaxHintQuestionsPerCall = 60;
    private const int MaxGeneratedQuestionsPerCall = 40;

    // AI-Services LearningPathQuestionRequest: slots ≤ 20, targets per slot ≤ 20 (app/schemas/learning_paths.py).
    private const int MaxAiSlotsPerCall = 20;
    private const int MaxAiTargetsPerSlot = 20;

    /// <summary>Bills one AI call of a learning path to the path's teacher.</summary>
    private Task<T> ChargeAiAsync<T>(Guid teacherId, string feature, int units,
        Func<CancellationToken, Task<T>> call, CancellationToken cancellationToken)
        => aiCredits is null ? call(cancellationToken) : aiCredits.RunAsync(teacherId, feature, units, call, cancellationToken);

    // ── Flashcards + session texts ──────────────────────────────────────────

    public async Task<LearningPathDetailDto> EnrichWithAiAsync(Guid learningPathId, CancellationToken cancellationToken = default)
    {
        var (path, client, subject, gradeLevel) = await PrepareAiAsync(learningPathId, cancellationToken);
        var lessonIds = path.Stages.Where(s => !s.IsDeleted && s.CurriculumNodeId.HasValue).Select(s => s.CurriculumNodeId!.Value).ToList();
        var lessons = (await LoadLessonsAsync(path.SubjectId, lessonIds, cancellationToken)).ToDictionary(l => l.LessonNodeId);

        var aiRequest = BuildAiRequest(path, lessons, subject, GradeDisplay(gradeLevel));
        var response = await ChargeAiAsync(path.TeacherId, TuteClass.Application.Services.AiCredits.AiFeatures.LearningPathContent, 0,
            ct => client.GenerateContentAsync(aiRequest, ct), cancellationToken);
        ApplyAiResponse(path, lessons, response);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return LearningPathMapping.ToDetail(path, forStudent: false);
    }

    // ── Hints ───────────────────────────────────────────────────────────────

    public async Task<LearningPathAiFillResultDto> GenerateHintsWithAiAsync(
        Guid learningPathId, CancellationToken cancellationToken = default)
    {
        var (path, client, subject, gradeLevel) = await PrepareAiAsync(learningPathId, cancellationToken);
        var targets = new Dictionary<string, (LearningPathActivity Activity, QuizQuestion Question, int Count)>();
        var questions = new List<LearningPathAiHintQuestion>();

        foreach (var activity in LearningProgressEngine.OrderedActivities(path)
                     .Where(a => a.Kind == LearningActivityKinds.Quiz && a.HintsAllowed > 0 && IsUntouched(a)))
        {
            var stage = StageOf(path, activity);
            var content = LearningContentJson.Deserialize<QuizContent>(activity.ContentJson) ?? new QuizContent([]);
            foreach (var q in content.Questions.Where(q => q.Hints.Count == 0))
            {
                if (questions.Count >= MaxHintQuestionsPerCall)
                    break;
                var key = $"{activity.ActivityId:N}:{q.Id:N}";
                var count = Math.Min(MaxHintsPerQuestion, activity.HintsAllowed);
                targets[key] = (activity, q, count);
                questions.Add(new LearningPathAiHintQuestion(
                    key, stage.Title, q.Level.ToString(), q.Type, q.Content,
                    q.Options.Select(o => o.Content).ToList(),
                    q.Options.Where(o => o.IsCorrect).Select(o => o.Content).ToList(),
                    count));
            }
        }

        if (questions.Count == 0)
            return new LearningPathAiFillResultDto(0, 0, 0, LearningPathMapping.ToDetail(path, forStudent: false));

        var hintRequest = new LearningPathAiHintRequest(subject, GradeDisplay(gradeLevel), questions);
        var response = await ChargeAiAsync(path.TeacherId, TuteClass.Application.Services.AiCredits.AiFeatures.LearningPathHints, questions.Count,
            ct => client.GenerateHintsAsync(hintRequest, ct), cancellationToken);
        var hintsByKey = new Dictionary<string, IReadOnlyList<string>>();
        var rejected = 0;
        foreach (var item in response.Items ?? [])
        {
            if (!targets.TryGetValue(item.QuestionKey, out var target))
            {
                rejected++;
                continue;
            }
            var safe = SafeHints(item.Hints ?? [], target.Question, target.Count, out var dropped);
            rejected += dropped;
            if (safe.Count > 0)
                hintsByKey[item.QuestionKey] = safe;
        }

        var updated = 0;
        foreach (var group in targets.Where(t => hintsByKey.ContainsKey(t.Key)).GroupBy(t => t.Value.Activity))
        {
            var activity = group.Key;
            var content = LearningContentJson.Deserialize<QuizContent>(activity.ContentJson) ?? new QuizContent([]);
            var next = content.Questions
                .Select(q => hintsByKey.TryGetValue($"{activity.ActivityId:N}:{q.Id:N}", out var hints) ? q with { Hints = hints } : q)
                .ToList();
            activity.ContentJson = LearningContentJson.Serialize(new QuizContent(next));
            Touch(path, activity);
            updated++;
        }

        if (updated > 0)
            path.AiEnriched = true;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new LearningPathAiFillResultDto(
            updated, hintsByKey.Values.Sum(h => h.Count), rejected, LearningPathMapping.ToDetail(path, forStudent: false));
    }

    /// <summary>Drops empty hints and any hint that quotes a correct option (it would give the answer away).</summary>
    public static IReadOnlyList<string> SafeHints(
        IEnumerable<string> hints, QuizQuestion question, int max, out int dropped)
    {
        var answers = question.Options
            .Where(o => o.IsCorrect)
            .Select(o => Normalize(o.Content))
            .Where(a => a.Length >= 3)
            .ToList();
        var result = new List<string>();
        dropped = 0;
        foreach (var hint in hints)
        {
            var text = Clip(hint, MaxHintLength);
            if (text is null || answers.Any(a => Normalize(text).Contains(a, StringComparison.Ordinal))
                || result.Any(r => string.Equals(r, text, StringComparison.OrdinalIgnoreCase)))
            {
                dropped++;
                continue;
            }
            if (result.Count < max)
                result.Add(text);
        }
        return result;
    }

    // ── Gap-fill questions ──────────────────────────────────────────────────

    public async Task<LearningPathAiFillResultDto> FillMissingQuestionsWithAiAsync(
        Guid learningPathId, CancellationToken cancellationToken = default)
    {
        var (path, client, subject, gradeLevel) = await PrepareAiAsync(learningPathId, cancellationToken);
        if (AiGrade(gradeLevel) is not int grade)
            throw new BadRequestException("Chỉ sinh câu hỏi bằng AI cho lớp từ khối 1 đến 12.");
        var context = await LoadPlanningContextAsync(path, cancellationToken);

        var (updated, added, rejected) = await TopUpQuestionsWithAiAsync(path, context, client, subject, grade, cancellationToken);
        if (updated > 0)
            path.AiEnriched = true;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "Learning path AI questions: PathId={PathId}, Added={Added}, Rejected={Rejected}", path.LearningPathId, added, rejected);
        return new LearningPathAiFillResultDto(updated, added, rejected, LearningPathMapping.ToDetail(path, forStudent: false));
    }

    /// <summary>Grade 1–12 as a number for the question pipeline; null for other grade levels (University, Other…).</summary>
    private static int? AiGrade(string gradeLevel) =>
        ClassGradeLevels.TryParse(gradeLevel, out var grade) && grade is >= ClassGradeLevel.Grade1 and <= ClassGradeLevel.Grade12
            ? (int)grade
            : null;

    /// <summary>
    /// One call to the verified question pipeline for the missing slots of untouched question activities (in path order,
    /// at most <see cref="MaxGeneratedQuestionsPerCall"/> questions and <see cref="MaxAiSlotsPerCall"/> slots — the
    /// AI-Services limits). Changes the tracked activities, does not save. Returns (activities updated, added, rejected).
    /// Activities in <paramref name="attempted"/> are skipped and the ones sent are added to it, so repeated calls move on
    /// to the next activities instead of asking again for the same ones.
    /// </summary>
    private async Task<(int Updated, int Added, int Rejected)> TopUpQuestionsWithAiAsync(
        LearningPath path, PlanningContext context, Common.Interfaces.ILearningPathAiClient client, string subject, int grade,
        CancellationToken cancellationToken, ISet<Guid>? attempted = null)
    {
        var slots = new List<LearningPathAiQuestionSlot>();
        var slotTargets = new Dictionary<string, (LearningPathActivity Activity, CognitiveLevel Level, HashSet<Guid> Nodes)>();
        var budget = MaxGeneratedQuestionsPerCall;
        foreach (var activity in LearningProgressEngine.OrderedActivities(path)
                     .Where(a => LearningActivityKinds.UsesQuestions(a.Kind) && a.MissingItemCount > 0 && IsUntouched(a)
                                 && attempted?.Contains(a.ActivityId) != true))
        {
            if (budget <= 0 || slots.Count >= MaxAiSlotsPerCall)
                break;
            var stage = StageOf(path, activity);
            var lesson = stage.CurriculumNodeId is Guid id && context.Lessons.TryGetValue(id, out var l) ? l : context.AllKnowledge;
            if (lesson.Knowledge.Count == 0)
                continue;
            var content = LearningContentJson.Deserialize<QuizContent>(activity.ContentJson) ?? new QuizContent([]);
            var whole = true;
            foreach (var (level, count) in LearningPathAdaptation.MissingByLevel(activity, stage.Strategy, content, path.AdvancedTests))
            {
                var take = Math.Min(Math.Min(count, budget), MaxAiTargetsPerSlot);
                if (take <= 0 || slots.Count >= MaxAiSlotsPerCall)
                {
                    whole = false;
                    break;
                }
                whole &= take == count;
                budget -= take;
                // Spread over the knowledge nodes that have the fewest questions in this activity.
                var perNode = content.Questions.Where(q => q.KnowledgeNodeId.HasValue)
                    .GroupBy(q => q.KnowledgeNodeId!.Value).ToDictionary(g => g.Key, g => g.Count());
                var order = lesson.Knowledge.OrderBy(k => perNode.GetValueOrDefault(k.NodeId)).ToList();
                var targets = Enumerable.Range(0, take)
                    .Select(i => order[i % order.Count])
                    .Select(k => new LearningPathAiQuestionTarget(k.NodeId, k.Name, k.Requirement))
                    .ToList();
                var key = $"{activity.ActivityId:N}:{level}";
                slotTargets[key] = (activity, level, lesson.Knowledge.Select(k => k.NodeId).ToHashSet());
                slots.Add(new LearningPathAiQuestionSlot(key, lesson.Name, lesson.ChapterName, level.ToString(), targets));
            }

            // Asked for everything it lacks: a later call should not ask for it again.
            if (whole)
                attempted?.Add(activity.ActivityId);
        }

        if (slots.Count == 0)
            return (0, 0, 0);

        var questionRequest = new LearningPathAiQuestionRequest(subject, grade, slots);
        var response = await ChargeAiAsync(path.TeacherId, TuteClass.Application.Services.AiCredits.AiFeatures.LearningPathQuestions,
            slots.Sum(slot => slot.Targets.Count), ct => client.GenerateQuestionsAsync(questionRequest, ct), cancellationToken);
        var added = 0;
        var rejected = 0;
        var touched = new HashSet<LearningPathActivity>();
        foreach (var slot in response.Slots ?? [])
        {
            if (!slotTargets.TryGetValue(slot.SlotKey, out var target))
            {
                rejected += slot.Questions?.Count ?? 0;
                continue;
            }

            var activity = target.Activity;
            var content = LearningContentJson.Deserialize<QuizContent>(activity.ContentJson) ?? new QuizContent([]);
            var stems = content.Questions.Select(q => Normalize(q.Content)).ToHashSet();
            var list = content.Questions.ToList();
            foreach (var generated in slot.Questions ?? [])
            {
                if (list.Count >= activity.RequestedItemCount)
                {
                    rejected++;
                    continue;
                }
                var question = ToQuizQuestion(generated, target.Level, target.Nodes, context.LessonOfKnowledge);
                if (question is null || !stems.Add(Normalize(question.Content)))
                {
                    rejected++;
                    continue;
                }
                list.Add(question);
                added++;
            }

            if (list.Count == content.Questions.Count)
                continue;
            activity.ContentJson = LearningContentJson.Serialize(new QuizContent(list));
            activity.MissingItemCount = Math.Max(0, activity.RequestedItemCount - list.Count);
            activity.ContentSource = list.Any(q => q.Source != LearningContentSources.Ai)
                ? LearningContentSources.BankAndAi
                : LearningContentSources.Ai;
            Touch(path, activity);
            touched.Add(activity);
        }

        return (touched.Count, added, rejected);
    }

    /// <summary>Guardrail for one generated MCQ; null when it must be rejected.</summary>
    public static QuizQuestion? ToQuizQuestion(
        LearningPathAiGeneratedQuestion generated,
        CognitiveLevel level,
        IReadOnlySet<Guid> allowedNodes,
        IReadOnlyDictionary<Guid, Guid> lessonOfKnowledge)
    {
        var stem = Clip(generated.Stem, 4000);
        if (stem is null || !allowedNodes.Contains(generated.KnowledgeNodeId))
            return null;
        var choices = (generated.Choices ?? [])
            .Select(c => (Label: (c.Label ?? string.Empty).Trim().ToUpperInvariant(), Content: Clip(c.Content, 1000)))
            .ToList();
        if (choices.Count is < 2 or > 6 || choices.Any(c => c.Label.Length == 0 || c.Content is null)
            || choices.Select(c => c.Label).Distinct().Count() != choices.Count
            || choices.Select(c => Normalize(c.Content!)).Distinct().Count() != choices.Count)
            return null;
        var correct = (generated.CorrectLabels ?? []).Select(l => l.Trim().ToUpperInvariant()).ToHashSet();
        if (correct.Count == 0 || !correct.IsSubsetOf(choices.Select(c => c.Label)))
            return null;

        return new QuizQuestion(
            Guid.NewGuid(),
            Guid.NewGuid(),
            generated.KnowledgeNodeId,
            lessonOfKnowledge.TryGetValue(generated.KnowledgeNodeId, out var lessonId) ? lessonId : null,
            level,
            "MCQ",
            stem,
            choices.Select(c => new QuizOption(Guid.NewGuid(), c.Content!, correct.Contains(c.Label))).ToList(),
            [],
            LearningContentSources.Ai,
            Clip(generated.Solution, 4000));
    }

    // ── Shared ──────────────────────────────────────────────────────────────

    private async Task<(LearningPath Path, Common.Interfaces.ILearningPathAiClient Client, string Subject, string GradeLevel)> PrepareAiAsync(
        Guid learningPathId, CancellationToken cancellationToken)
    {
        var path = await LoadForTeacherAsync(learningPathId, cancellationToken);
        if (path.Status is not (LearningPathStatuses.Draft or LearningPathStatuses.Published))
            throw new BadRequestException("Chỉ dùng AI cho lộ trình nháp hoặc đang chạy.");
        if (aiClient is null)
            throw new ServiceUnavailableException("Dịch vụ AI chưa được cấu hình.");
        var classEntity = await classRepository.GetByIdWithDetailsAsync(path.ClassId, cancellationToken)
                          ?? throw new NotFoundException("Class", path.ClassId);
        return (path, aiClient, classEntity.Subject.SubjectName, classEntity.GradeLevel);
    }

    /// <summary>"Grade10" → "10" for prompts; other values (University, Other…) are passed as stored.</summary>
    private static string GradeDisplay(string stored) =>
        ClassGradeLevels.TryParse(stored, out var g) && g is >= ClassGradeLevel.Grade1 and <= ClassGradeLevel.Grade12
            ? ((int)g).ToString(System.Globalization.CultureInfo.InvariantCulture)
            : stored;

    private static string Normalize(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

    private static LearningPathAiRequest BuildAiRequest(
        LearningPath path, IReadOnlyDictionary<Guid, PlannerLesson> lessons, string subject, string gradeLevel)
    {
        var stages = new List<LearningPathAiStage>();
        var sessions = new List<LearningPathAiSession>();
        foreach (var stage in path.Stages.Where(s => !s.IsDeleted).OrderBy(s => s.OrderIndex))
        {
            var key = stage.StageId.ToString("D");
            var activities = stage.Sessions.Where(s => !s.IsDeleted).SelectMany(s => s.Activities).Where(a => !a.IsDeleted).ToList();
            if (stage.CurriculumNodeId is Guid lessonId && lessons.TryGetValue(lessonId, out var lesson))
            {
                var flashcardCount = activities
                    .Where(a => a.Kind == LearningActivityKinds.Flashcard)
                    .Select(a => a.RequestedItemCount)
                    .DefaultIfEmpty(0)
                    .Max();
                stages.Add(new LearningPathAiStage(
                    key, lesson.Name, lesson.ChapterName, stage.Strategy, stage.BaselinePercent, flashcardCount,
                    lesson.Knowledge.Select(k => new LearningPathAiKnowledge(k.NodeId, k.Name, k.Requirement)).ToList()));
            }

            sessions.AddRange(stage.Sessions.Where(s => !s.IsDeleted).OrderBy(s => s.OrderIndex).Select(s => new LearningPathAiSession(
                s.SessionId.ToString("D"), key, s.OrderIndex,
                s.Activities.Where(a => !a.IsDeleted).OrderBy(a => a.OrderIndex).Select(a => a.Kind).ToList())));
        }

        return new LearningPathAiRequest(subject, gradeLevel, path.LearnerTier, path.Goal, stages, sessions);
    }

    /// <summary>Guardrails: unknown stage/session/node ids are dropped, texts clipped, touched activities never changed.</summary>
    private static void ApplyAiResponse(
        LearningPath path, IReadOnlyDictionary<Guid, PlannerLesson> lessons, LearningPathAiResponse response)
    {
        var stageByKey = path.Stages.ToDictionary(s => s.StageId.ToString("D"), StringComparer.OrdinalIgnoreCase);
        var applied = false;

        foreach (var content in response.Stages ?? [])
        {
            if (!stageByKey.TryGetValue(content.StageKey, out var stage)
                || stage.CurriculumNodeId is not Guid lessonId
                || !lessons.TryGetValue(lessonId, out var lesson))
                continue;
            var allowed = lesson.Knowledge.Select(k => k.NodeId).ToHashSet();
            var cards = (content.Flashcards ?? [])
                .Where(c => allowed.Contains(c.KnowledgeNodeId)
                            && !string.IsNullOrWhiteSpace(c.Front) && !string.IsNullOrWhiteSpace(c.Back))
                .Select(c => new FlashcardItem(
                    Guid.NewGuid(), c.KnowledgeNodeId,
                    Clip(c.Front, MaxAiTextLength)!, Clip(c.Back, MaxAiTextLength)!,
                    Clip(c.Example, MaxAiTextLength), Clip(c.CommonMistake, MaxAiTextLength), Clip(c.Hint, MaxAiTextLength)))
                .ToList();
            if (cards.Count == 0)
                continue;

            foreach (var activity in stage.Sessions.Where(s => !s.IsDeleted).SelectMany(s => s.Activities)
                         .Where(a => !a.IsDeleted && a.Kind == LearningActivityKinds.Flashcard && IsUntouched(a)
                                     && a.ContentSource is not (LearningContentSources.Teacher or LearningContentSources.KnowledgeCard)))
            {
                var take = cards.Take(activity.RequestedItemCount).ToList();
                activity.ContentJson = LearningContentJson.Serialize(new FlashcardContent(take));
                activity.ContentSource = LearningContentSources.Ai;
                activity.MissingItemCount = Math.Max(0, activity.RequestedItemCount - take.Count);
                applied = true;
            }
        }

        var sessionByKey = path.Stages.SelectMany(s => s.Sessions)
            .ToDictionary(s => s.SessionId.ToString("D"), StringComparer.OrdinalIgnoreCase);
        foreach (var text in response.Sessions ?? [])
        {
            if (!sessionByKey.TryGetValue(text.SessionKey, out var session)
                || session.Activities.Any(a => !a.IsDeleted && !IsUntouched(a)))
                continue;
            if (!string.IsNullOrWhiteSpace(text.Title))
                session.Title = Clip(text.Title, 300)!;
            if (!string.IsNullOrWhiteSpace(text.Goal))
                session.Goal = Clip(text.Goal, 1000);
            applied = true;
        }

        if (!string.IsNullOrWhiteSpace(response.Rationale))
        {
            path.Rationale = Clip(response.Rationale, 4000);
            applied = true;
        }

        if (applied)
        {
            path.AiEnriched = true;
            path.UpdatedAt = DateTime.UtcNow;
        }
    }
}
