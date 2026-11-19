using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Analytics;
using TuteClass.Application.Services.LearningPaths.Content;
using TuteClass.Application.Services.LearningPaths.Models;
using TuteClass.Application.Services.LearningPaths.Planning;
using TuteClass.Domain.Entities.Curriculum;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.LearningPaths;

/// <summary>
/// Orchestration only. Rules live in <see cref="LearningPathPlanner"/>, <see cref="LearningPathAdaptation"/>,
/// <see cref="LearningContentBuilder"/>, <see cref="LearningActivityGrader"/> and <see cref="LearningProgressEngine"/>
/// (all pure, unit tested). Partial files: Student, Adaptation, Editing, Ai.
/// </summary>
public sealed partial class LearningPathService(
    ILearningPathRepository learningPathRepository,
    IClassRepository classRepository,
    IUserRepository userRepository,
    ICurriculumRepository curriculumRepository,
    IStudentAssessmentService assessmentService,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    INotificationOutboxWriter notificationWriter,
    ILearningPathAiClient? aiClient,
    ILogger<LearningPathService> logger,
    TuteClass.Application.Services.AiCredits.IAiCreditService? aiCredits = null) : ILearningPathService
{
    private const int MaxTitleLength = 200;
    private const int MaxDescriptionLength = 2000;

    private static readonly string[] StudentVisibleStatuses = [LearningPathStatuses.Published, LearningPathStatuses.Completed];

    // ── Teacher ─────────────────────────────────────────────────────────────

    public async Task<LearningPathSuggestionDto> GetSuggestionAsync(
        Guid classId, Guid studentId, IReadOnlyList<Guid>? nodeIds, CancellationToken cancellationToken = default)
    {
        var (classEntity, _) = await EnsureTeacherOwnsClassAsync(classId, cancellationToken);
        var signals = await assessmentService.GetLearningSignalsAsync(classId, studentId, cancellationToken);
        var mastery = LearningMasteryBuilder.ByLesson(signals.Questions);
        var tier = LearningPathPlanner.ComputeTier(signals.Profile.AverageScoreOn10, signals.Profile.GradedAssignmentCount);

        IReadOnlyList<(Guid Id, string Name, string? Chapter)> lessons;
        if (nodeIds is { Count: > 0 })
        {
            lessons = (await LoadLessonsAsync(classEntity.SubjectId, nodeIds, cancellationToken))
                .Select(l => (l.LessonNodeId, l.Name, l.ChapterName))
                .ToList();
        }
        else
        {
            lessons = signals.Questions
                .Where(q => q.IncludeInMastery && q.LessonNodeId.HasValue)
                .GroupBy(q => q.LessonNodeId!.Value)
                .Select(g => (g.Key, g.First().LessonName ?? "Bài học", g.First().ChapterName))
                .ToList();
        }

        // The wizard opens on the textbook series that holds the weak lessons, so it needs each lesson's series.
        var seriesOf = lessons.Count == 0
            ? new Dictionary<Guid, Guid>()
            : (await curriculumRepository.ListByIdsAsync(lessons.Select(l => l.Id).Distinct().ToList(), cancellationToken))
                .ToDictionary(n => n.CurriculumNodeId, n => n.TextbookSeriesId);

        var result = lessons
            .Select(l =>
            {
                mastery.TryGetValue(l.Id, out var m);
                var c = LearningPathPlanner.ClassifyLesson(m, tier, LearningPathGoals.Auto);
                return new LessonSuggestionDto(
                    l.Id, l.Name, l.Chapter, c.Percent, c.QuestionCount,
                    m?.Level(CognitiveLevel.Recognize).Percent,
                    m?.Level(CognitiveLevel.Understand).Percent,
                    m?.Level(CognitiveLevel.Apply).Percent,
                    c.Strategy, LearningPathPlanner.StrategyLabel(c.Strategy), c.Reason,
                    seriesOf.TryGetValue(l.Id, out var series) ? series : null);
            })
            .ToList();
        if (nodeIds is not { Count: > 0 })
            result = result.OrderBy(r => r.Percent ?? 101m).ThenBy(r => r.Name).ToList();

        return new LearningPathSuggestionDto(
            studentId, classEntity.SubjectId, classEntity.GradeLevel, tier, LearningPathPlanner.TierLabel(tier),
            signals.Profile.AverageScoreOn10, signals.Profile.GradedAssignmentCount, result);
    }

    public async Task<IReadOnlyList<LearningPathTrackingDto>> ListForTeacherAsync(
        Guid? classId, string? status, CancellationToken cancellationToken = default)
    {
        var teacherId = await RequireTeacherIdAsync(cancellationToken);
        string[]? statuses = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            var normalized = status.Trim().ToUpperInvariant();
            if (normalized is not (LearningPathStatuses.Draft or LearningPathStatuses.Published
                or LearningPathStatuses.Completed or LearningPathStatuses.Archived))
                throw new BadRequestException("Trạng thái lộ trình không hợp lệ.");
            statuses = [normalized];
        }

        var paths = await learningPathRepository.ListForTeacherAsync(teacherId, classId, statuses, cancellationToken);
        if (paths.Count == 0)
            return [];
        var names = await learningPathRepository.GetDisplayNamesAsync(
            paths.Select(p => p.ClassId).Distinct().ToList(),
            paths.Select(p => p.StudentId).Distinct().ToList(),
            cancellationToken);
        var today = VietnamToday();
        return paths.Select(p => LearningPathMapping.ToTracking(p, names, today)).ToList();
    }

    public async Task<LearningPathDetailDto> CreateAsync(
        Guid classId, Guid studentId, CreateLearningPathInput input, CancellationToken cancellationToken = default)
    {
        var (classEntity, teacherId) = await EnsureTeacherOwnsClassAsync(classId, cancellationToken);
        if (input.NodeIds is not { Count: > 0 })
            throw new BadRequestException("Cần chọn ít nhất một chương/bài học.");

        var signals = await assessmentService.GetLearningSignalsAsync(classId, studentId, cancellationToken);
        var lessons = await LoadLessonsAsync(classEntity.SubjectId, input.NodeIds, cancellationToken);
        var mastery = LearningMasteryBuilder.ByLesson(signals.Questions);
        var goal = string.IsNullOrWhiteSpace(input.Goal) ? LearningPathGoals.Auto : input.Goal.Trim().ToUpperInvariant();
        var weekdays = (input.Weekdays ?? []).ToList();

        var plannerInput = new PlannerInput(
            lessons, mastery, signals.Profile.AverageScoreOn10, signals.Profile.GradedAssignmentCount,
            goal, input.StartDate, input.Weeks, weekdays, input.SessionMinutes, input.IncludePreTest ?? true);
        PlannedPath plan;
        try
        {
            plan = LearningPathPlanner.Build(plannerInput);
        }
        catch (ArgumentException ex)
        {
            throw new BadRequestException(ex.Message);
        }

        var knowledgeIds = lessons.SelectMany(l => l.Knowledge).Select(k => k.NodeId).Distinct().ToList();
        var candidates = await learningPathRepository.GetBankQuestionCandidatesAsync(
            teacherId, knowledgeIds, studentId, cancellationToken);

        var pathId = Guid.NewGuid();
        var path = new LearningPath
        {
            LearningPathId = pathId,
            ClassId = classId,
            StudentId = studentId,
            SubjectId = classEntity.SubjectId,
            TeacherId = teacherId,
            Title = Clip(string.IsNullOrWhiteSpace(input.Title)
                ? $"Lộ trình {classEntity.Subject.SubjectName}: {lessons[0].Name}" + (lessons.Count > 1 ? $" và {lessons.Count - 1} bài khác" : string.Empty)
                : input.Title, MaxTitleLength)!,
            Description = Clip(input.Description, MaxDescriptionLength),
            Goal = goal,
            Status = LearningPathStatuses.Draft,
            LearnerTier = plan.LearnerTier,
            StartDate = input.StartDate,
            Weeks = input.Weeks,
            Weekdays = string.Join(',', weekdays),
            SessionMinutes = input.SessionMinutes,
            HasPreTest = plan.HasPreTest,
            BaselineJson = JsonSerializer.Serialize(new
            {
                averageScoreOn10 = signals.Profile.AverageScoreOn10,
                gradedAssignmentCount = signals.Profile.GradedAssignmentCount,
                gradeBand = signals.Profile.GradeBand,
                lessons = lessons.Select(l => new
                {
                    lessonNodeId = l.LessonNodeId,
                    name = l.Name,
                    percent = mastery.TryGetValue(l.LessonNodeId, out var m) ? m.Overall.Percent : null,
                    questionCount = mastery.TryGetValue(l.LessonNodeId, out var m2) ? m2.Overall.Count : 0,
                    byLevel = mastery.TryGetValue(l.LessonNodeId, out var m3)
                        ? m3.ByLevel.ToDictionary(kv => kv.Key.ToString(), kv => new { kv.Value.Count, kv.Value.Percent })
                        : null
                })
            }, LearningContentJson.Options),
            InputHash = ComputeHash(plannerInput),
            Rationale = plan.Rationale,
            CreatedByUserId = currentUser.UserId
        };

        var context = new PlanningContext(lessons, candidates, new HashSet<Guid>(), path.LearningPathId.ToString("N"));
        BuildTree(path, plan, context);
        await learningPathRepository.AddAsync(path, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Learning path created: PathId={PathId}, StudentId={StudentId}, Tier={Tier}, Stages={Stages}, PreTest={PreTest}",
            path.LearningPathId, studentId, path.LearnerTier, path.Stages.Count, path.HasPreTest);
        return LearningPathMapping.ToDetail(path, forStudent: false);
    }

    public async Task<IReadOnlyList<LearningPathSummaryDto>> ListForStudentAsync(
        Guid classId, Guid studentId, CancellationToken cancellationToken = default)
    {
        await EnsureTeacherOwnsClassAsync(classId, cancellationToken);
        var paths = await learningPathRepository.ListForStudentInClassAsync(classId, studentId, cancellationToken);
        return paths.Select(LearningPathMapping.ToSummary).ToList();
    }

    public async Task<LearningPathDetailDto> GetForTeacherAsync(Guid learningPathId, CancellationToken cancellationToken = default)
    {
        var path = await LoadForTeacherAsync(learningPathId, cancellationToken);
        return LearningPathMapping.ToDetail(path, forStudent: false);
    }

    public async Task<LearningPathDetailDto> PublishAsync(Guid learningPathId, CancellationToken cancellationToken = default)
    {
        var path = await LoadForTeacherAsync(learningPathId, cancellationToken);
        if (path.Status != LearningPathStatuses.Draft)
            throw new BadRequestException("Chỉ công bố được lộ trình nháp.");
        var blockers = PublishBlockers(path);
        if (blockers.Count > 0)
            throw new BadRequestException(
                "Chưa công bố được vì " + string.Join("; ", blockers.Take(5))
                + (blockers.Count > 5 ? $" và {blockers.Count - 5} nhiệm vụ khác" : string.Empty)
                + ". Bổ sung câu từ kho đề, nhờ AI sinh bù hoặc giảm số câu của nhiệm vụ.");

        var now = DateTime.UtcNow;
        if (DropEmptyPractice(path, now) > 0)
            LearningPathAdaptation.Renumber(path);
        if (LearningProgressEngine.OrderedActivities(path).Count == 0)
            throw new BadRequestException("Lộ trình chưa có hoạt động nào.");

        path.Status = LearningPathStatuses.Published;
        path.PublishedAt = now;
        path.UpdatedAt = now;
        LearningProgressEngine.Refresh(path, now);

        var studentUserId = await GetStudentUserIdAsync(path, cancellationToken);
        if (studentUserId is Guid userId)
        {
            await NotifyAsync(
                NotificationEventTypes.LearningPathPublished,
                $"learning_path.published:{path.LearningPathId:D}",
                "Lộ trình học mới",
                $"Thầy/cô đã tạo lộ trình \"{path.Title}\" cho em, bắt đầu từ {path.StartDate:dd/MM/yyyy}.",
                path,
                [userId],
                cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return LearningPathMapping.ToDetail(path, forStudent: false);
    }

    public async Task<LearningPathDetailDto> ArchiveAsync(Guid learningPathId, CancellationToken cancellationToken = default)
    {
        var path = await LoadForTeacherAsync(learningPathId, cancellationToken);
        if (path.Status is not (LearningPathStatuses.Published or LearningPathStatuses.Completed))
            throw new BadRequestException("Chỉ lưu trữ lộ trình đã công bố hoặc đã hoàn thành.");
        path.Status = LearningPathStatuses.Archived;
        path.UpdatedAt = DateTime.UtcNow;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return LearningPathMapping.ToDetail(path, forStudent: false);
    }

    public async Task DeleteAsync(Guid learningPathId, CancellationToken cancellationToken = default)
    {
        var path = await LoadForTeacherAsync(learningPathId, cancellationToken);
        if (path.Status is not (LearningPathStatuses.Draft or LearningPathStatuses.Archived))
            throw new BadRequestException("Chỉ xoá được lộ trình nháp hoặc đã lưu trữ.");
        var now = DateTime.UtcNow;
        path.IsDeleted = true;
        path.DeletedAt = now;
        path.DeletedByUserId = currentUser.UserId;
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    // ── Report ──────────────────────────────────────────────────────────────

    public async Task<LearningPathReportDto> GetReportAsync(Guid learningPathId, CancellationToken cancellationToken = default)
    {
        var path = await learningPathRepository.GetTreeAsync(learningPathId, cancellationToken)
                   ?? throw new NotFoundException("LearningPath", learningPathId);
        await EnsureCanReadAsync(path, cancellationToken);

        var activities = LearningProgressEngine.OrderedActivities(path);
        var final = activities.FirstOrDefault(a => a.Kind == LearningActivityKinds.FinalTest);
        var pre = activities.FirstOrDefault(a => a.Kind == LearningActivityKinds.PreTest);
        var finalItems = LearningContentJson.Deserialize<GradeResult>(final?.LastResultJson)?.Items ?? [];
        var finalDone = final is { CompletedAt: not null };
        var preDone = pre is { CompletedAt: not null };

        var stages = path.Stages
            .Where(s => !s.IsDeleted && StageStrategies.IsLesson(s.Strategy))
            .OrderBy(s => s.OrderIndex)
            .Select(stage =>
            {
                var checkpoints = stage.Sessions.Where(x => !x.IsDeleted).SelectMany(x => x.Activities)
                    .Where(a => !a.IsDeleted && a.Kind == LearningActivityKinds.Checkpoint && a.BestScorePercent.HasValue)
                    .ToList();
                var items = finalItems.Where(i => i.LessonNodeId == stage.CurriculumNodeId).ToList();
                decimal? finalPercent = items.Count == 0 ? null : Math.Round(items.Sum(i => i.Earned) / items.Count * 100m, 2);
                return new StageImprovementDto(
                    stage.StageId,
                    stage.Title,
                    stage.Strategy,
                    stage.BaselinePercent,
                    stage.BaselineQuestionCount,
                    stage.PreTestPercent,
                    stage.PreTestQuestionCount,
                    checkpoints.Count == 0 ? null : checkpoints.Max(a => a.BestScorePercent),
                    finalPercent,
                    items.Count,
                    Delta(finalPercent, stage.BaselinePercent),
                    Delta(finalPercent, stage.PreTestPercent),
                    stage.AdjustedByPreTest,
                    stage.RemedialCount);
            })
            .ToList();

        var comparable = preDone && finalDone;
        var note = comparable
            ? "Bài đầu vào và bài tổng kết cùng ma trận (30% Nhận biết, 40% Thông hiểu, 30% Vận dụng) trên cùng các bài học, "
              + "nên chênh lệch giữa hai bài phản ánh mức cải thiện trong lộ trình. Số câu mỗi bài còn ít, cần đọc kèm số câu."
            : path.HasPreTest
                ? "Cần hoàn thành cả bài đầu vào và bài tổng kết để so sánh. Hiện chỉ so được với dữ liệu trước lộ trình (khác ma trận, chỉ để tham khảo)."
                : "Lộ trình không có bài đầu vào; so sánh với dữ liệu trước lộ trình khác ma trận nên chỉ để tham khảo, chưa kết luận về năng lực.";

        return new LearningPathReportDto(
            path.LearningPathId,
            path.Status,
            LearningPathMapping.ToSummary(path).ProgressPercent,
            preDone ? pre!.LastScorePercent : null,
            finalDone ? final!.LastScorePercent : null,
            comparable ? Delta(final!.LastScorePercent, pre!.LastScorePercent) : null,
            comparable,
            note,
            stages);
    }

    private static decimal? Delta(decimal? after, decimal? before) =>
        after is { } a && before is { } b ? Math.Round(a - b, 2) : null;

    // ── Building ────────────────────────────────────────────────────────────

    /// <summary>Everything needed to build activity content for one path.</summary>
    private sealed class PlanningContext(
        IReadOnlyList<PlannerLesson> lessons,
        IReadOnlyList<BankQuestionCandidate> candidates,
        HashSet<Guid> used,
        string seed)
    {
        public IReadOnlyDictionary<Guid, PlannerLesson> Lessons { get; } = lessons.ToDictionary(l => l.LessonNodeId);
        public IReadOnlyList<BankQuestionCandidate> Candidates { get; } = candidates;
        public HashSet<Guid> Used { get; set; } = used;
        public string Seed { get; } = seed;

        public IReadOnlyDictionary<Guid, Guid> LessonOfKnowledge { get; } = lessons
            .SelectMany(l => l.Knowledge.Select(k => (k.NodeId, l.LessonNodeId)))
            .GroupBy(x => x.NodeId)
            .ToDictionary(g => g.Key, g => g.First().LessonNodeId);

        public PlannerLesson AllKnowledge { get; } =
            new(Guid.Empty, "Tổng hợp", null, lessons.SelectMany(l => l.Knowledge).ToList());
    }

    private static void BuildTree(LearningPath path, PlannedPath plan, PlanningContext context)
    {
        foreach (var plannedStage in plan.Stages)
        {
            var stage = new LearningPathStage
            {
                LearningPathId = path.LearningPathId,
                OrderIndex = plannedStage.OrderIndex,
                CurriculumNodeId = plannedStage.Lesson?.LessonNodeId,
                Title = Clip(plannedStage.Title, 300)!,
                ChapterName = Clip(plannedStage.ChapterName, 300),
                Strategy = plannedStage.Strategy,
                BaselinePercent = plannedStage.BaselinePercent,
                BaselineQuestionCount = plannedStage.BaselineQuestionCount,
                StrategyReason = Clip(plannedStage.Reason, 500)
            };

            foreach (var plannedSession in plannedStage.Sessions)
            {
                var session = new LearningPathSession
                {
                    StageId = stage.StageId,
                    OrderIndex = plannedSession.OrderIndex,
                    WeekIndex = plannedSession.WeekIndex,
                    ScheduledDate = plannedSession.Date,
                    Minutes = plannedSession.Minutes,
                    Title = Clip(plannedSession.Title, 300)!,
                    Goal = Clip(plannedSession.Goal, 1000)
                };
                AddActivities(path, session, plannedSession.Activities, plannedStage.Lesson, context);
                stage.Sessions.Add(session);
            }

            path.Stages.Add(stage);
        }

        LearningPathAdaptation.Renumber(path);
    }

    /// <summary>Adds planned activities to <paramref name="session"/> (local order; call Renumber afterwards).</summary>
    private static void AddActivities(
        LearningPath path,
        LearningPathSession session,
        IReadOnlyList<PlannedActivity> planned,
        PlannerLesson? lesson,
        PlanningContext context)
    {
        var order = session.Activities.Where(a => !a.IsDeleted).Select(a => a.OrderIndex).DefaultIfEmpty(0).Max();
        foreach (var activity in planned)
        {
            order++;
            var (contentJson, source, missing) = BuildContent(activity, lesson ?? context.AllKnowledge, context);
            session.Activities.Add(new LearningPathActivity
            {
                SessionId = session.SessionId,
                LearningPathId = path.LearningPathId,
                OrderIndex = order,
                Kind = activity.Kind,
                Title = Clip(activity.Title, 300)!,
                Instructions = Clip(activity.Instructions, 2000),
                TargetLevel = activity.Level,
                EstimatedMinutes = activity.Minutes,
                RequestedItemCount = activity.ItemCount,
                MissingItemCount = missing,
                PassThresholdPercent = activity.PassThresholdPercent,
                MaxAttempts = activity.MaxAttempts,
                HintsAllowed = activity.HintsAllowed,
                CanTestOut = activity.CanTestOut,
                XpReward = activity.XpReward,
                ContentJson = contentJson,
                ContentSource = source,
                Status = LearningActivityStatuses.Locked
            });
        }
    }

    private static (string Json, string Source, int Missing) BuildContent(
        PlannedActivity planned, PlannerLesson lesson, PlanningContext context)
    {
        switch (planned.Kind)
        {
            case LearningActivityKinds.Flashcard:
            {
                var content = LearningContentBuilder.BuildFlashcards(lesson, planned.ItemCount);
                return (LearningContentJson.Serialize(content), LearningContentSources.Curriculum,
                    Math.Max(0, planned.ItemCount - content.Cards.Count));
            }
            case LearningActivityKinds.Matching:
            {
                var content = LearningContentBuilder.BuildMatching(lesson, planned.ItemCount);
                return (LearningContentJson.Serialize(content), LearningContentSources.Curriculum,
                    Math.Max(0, planned.ItemCount - content.Pairs.Count));
            }
            default:
            {
                var (questions, missing) = LearningContentBuilder.PickQuestions(
                    context.Candidates, lesson, context.LessonOfKnowledge, planned.LevelCounts, context.Used, context.Seed,
                    allowReuse: planned.Kind == LearningActivityKinds.FinalTest);
                return (LearningContentJson.Serialize(new QuizContent(questions)), LearningContentSources.Bank, missing);
            }
        }
    }

    /// <summary>Bank question ids already placed in (non-deleted) activities of the path.</summary>
    private static HashSet<Guid> UsedQuestionIds(LearningPath path) =>
        LearningProgressEngine.OrderedActivities(path)
            .Where(a => LearningActivityKinds.UsesQuestions(a.Kind))
            .SelectMany(a => LearningContentJson.Deserialize<QuizContent>(a.ContentJson)?.Questions ?? [])
            .Where(q => q.Source != LearningContentSources.Ai)
            .Select(q => q.SourceQuestionId)
            .ToHashSet();

    private async Task<PlanningContext> LoadPlanningContextAsync(LearningPath path, CancellationToken cancellationToken)
    {
        var lessonIds = path.Stages
            .Where(s => !s.IsDeleted && s.CurriculumNodeId.HasValue)
            .Select(s => s.CurriculumNodeId!.Value)
            .ToList();
        var lessons = lessonIds.Count == 0 ? [] : await LoadLessonsAsync(path.SubjectId, lessonIds, cancellationToken);
        var knowledgeIds = lessons.SelectMany(l => l.Knowledge).Select(k => k.NodeId).Distinct().ToList();
        var candidates = await learningPathRepository.GetBankQuestionCandidatesAsync(
            path.TeacherId, knowledgeIds, path.StudentId, cancellationToken);
        return new PlanningContext(lessons, candidates, UsedQuestionIds(path), path.LearningPathId.ToString("N"));
    }

    /// <summary>Resolves chapters / lessons / knowledge ids to lessons with their knowledge children, in curriculum order.</summary>
    private async Task<IReadOnlyList<PlannerLesson>> LoadLessonsAsync(
        Guid subjectId, IReadOnlyList<Guid> nodeIds, CancellationToken cancellationToken)
    {
        var distinct = nodeIds.Distinct().ToList();
        var picked = await curriculumRepository.ListByIdsAsync(distinct, cancellationToken);
        if (picked.Count != distinct.Count)
            throw new BadRequestException("Có nút chương trình không tồn tại.");
        if (picked.Any(n => n.SubjectId != subjectId))
            throw new BadRequestException("Nút chương trình không thuộc môn của lớp.");
        if (picked.Select(n => (n.TextbookSeriesId, n.GradeLevel)).Distinct().Count() > 1)
            throw new BadRequestException("Các bài phải cùng một bộ sách và khối lớp.");

        var first = picked[0];
        var all = await curriculumRepository.ListNodesAsync(first.SubjectId, first.GradeLevel, first.TextbookSeriesId, cancellationToken);
        var byId = all.ToDictionary(n => n.CurriculumNodeId);
        var children = all.Where(n => n.ParentId.HasValue).ToLookup(n => n.ParentId!.Value);

        var lessonIds = new HashSet<Guid>();
        foreach (var node in picked)
        {
            switch (node.NodeType)
            {
                case CurriculumNodeType.Chapter:
                    foreach (var lesson in children[node.CurriculumNodeId].Where(c => c.NodeType == CurriculumNodeType.Lesson))
                        lessonIds.Add(lesson.CurriculumNodeId);
                    break;
                case CurriculumNodeType.Lesson:
                    lessonIds.Add(node.CurriculumNodeId);
                    break;
                case CurriculumNodeType.Knowledge when node.ParentId is Guid parent:
                    lessonIds.Add(parent);
                    break;
            }
        }

        int ChapterOrder(CurriculumNode lesson) =>
            lesson.ParentId is Guid p && byId.TryGetValue(p, out var chapter) ? chapter.SortOrder : int.MaxValue;

        var lessons = lessonIds
            .Where(byId.ContainsKey)
            .Select(id => byId[id])
            .OrderBy(ChapterOrder)
            .ThenBy(l => l.SortOrder)
            .Select(l => new PlannerLesson(
                l.CurriculumNodeId,
                l.Name,
                l.ParentId is Guid p && byId.TryGetValue(p, out var chapter) ? chapter.Name : null,
                children[l.CurriculumNodeId]
                    .Where(k => k.NodeType == CurriculumNodeType.Knowledge)
                    .OrderBy(k => k.SortOrder)
                    .Select(k => new PlannerKnowledge(k.CurriculumNodeId, k.Name, k.Requirement))
                    .ToList()))
            .ToList();
        if (lessons.Count == 0)
            throw new BadRequestException("Không tìm thấy bài học nào trong các nút đã chọn.");
        return lessons;
    }

    // ── Notifications ───────────────────────────────────────────────────────

    private Task NotifyAsync(
        string eventType, string operationKey, string title, string summary, LearningPath path,
        IReadOnlyList<Guid> recipients, CancellationToken cancellationToken) =>
        notificationWriter.EnqueueAsync(
            new NotificationOutboxEnqueueCommand(
                eventType, operationKey, NotificationCategory.Assignment, title, summary, summary,
                path.Title, "LearningPath", path.LearningPathId, path.ClassId, recipients),
            cancellationToken);

    private async Task<Guid?> GetStudentUserIdAsync(LearningPath path, CancellationToken cancellationToken) =>
        (await classRepository.GetEnrollmentAsync(path.ClassId, path.StudentId, cancellationToken))?.Student?.UserId;

    private async Task<Guid?> GetTeacherUserIdAsync(LearningPath path, CancellationToken cancellationToken) =>
        (await classRepository.GetByIdWithDetailsAsync(path.ClassId, cancellationToken))?.Teacher?.UserId;

    // ── Access ──────────────────────────────────────────────────────────────

    private async Task<(ClassEntity Class, Guid TeacherId)> EnsureTeacherOwnsClassAsync(
        Guid classId, CancellationToken cancellationToken)
    {
        var teacherId = await RequireTeacherIdAsync(cancellationToken);
        var classEntity = await classRepository.GetByIdWithDetailsAsync(classId, cancellationToken)
                          ?? throw new NotFoundException("Class", classId);
        if (classEntity.TeacherId != teacherId)
            throw new ForbiddenException("Bạn chỉ quản lý lộ trình của lớp mình.");
        return (classEntity, teacherId);
    }

    private async Task<LearningPath> LoadForTeacherAsync(Guid learningPathId, CancellationToken cancellationToken)
    {
        var teacherId = await RequireTeacherIdAsync(cancellationToken);
        var path = await learningPathRepository.GetTreeAsync(learningPathId, cancellationToken)
                   ?? throw new NotFoundException("LearningPath", learningPathId);
        if (path.TeacherId != teacherId)
            throw new ForbiddenException("Bạn chỉ quản lý lộ trình của lớp mình.");
        return path;
    }

    private async Task<LearningPath> LoadForStudentAsync(Guid learningPathId, CancellationToken cancellationToken)
    {
        var studentId = await RequireStudentIdAsync(cancellationToken);
        var path = await learningPathRepository.GetTreeAsync(learningPathId, cancellationToken);
        if (path is null || path.StudentId != studentId || !StudentVisibleStatuses.Contains(path.Status))
            throw new NotFoundException("LearningPath", learningPathId);
        return path;
    }

    private async Task EnsureCanReadAsync(LearningPath path, CancellationToken cancellationToken)
    {
        var user = await RequireUserAsync(cancellationToken);
        if (user.TeacherProfile?.TeacherId == path.TeacherId)
            return;
        if (user.StudentProfile?.StudentId == path.StudentId && StudentVisibleStatuses.Contains(path.Status))
            return;
        throw new NotFoundException("LearningPath", path.LearningPathId);
    }

    private async Task<Guid> RequireTeacherIdAsync(CancellationToken cancellationToken) =>
        (await RequireUserAsync(cancellationToken)).TeacherProfile?.TeacherId
        ?? throw new ForbiddenException("Chỉ giáo viên mới thực hiện được thao tác này.");

    private async Task<Guid> RequireStudentIdAsync(CancellationToken cancellationToken) =>
        (await RequireUserAsync(cancellationToken)).StudentProfile?.StudentId
        ?? throw new ForbiddenException("Chỉ học sinh mới thực hiện được thao tác này.");

    private async Task<User> RequireUserAsync(CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            throw new UnauthorizedException();
        return await userRepository.GetByIdWithProfilesAsync(currentUser.UserId.Value, asNoTracking: true, cancellationToken)
               ?? throw new NotFoundException("User", currentUser.UserId.Value);
    }

    // ── Utils ───────────────────────────────────────────────────────────────

    private static string ComputeHash(PlannerInput input)
    {
        var json = JsonSerializer.Serialize(input, LearningContentJson.Options);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json))).ToLowerInvariant();
    }

    private static bool IsUntouched(LearningPathActivity a) =>
        a.AttemptCount == 0 && !LearningProgressEngine.IsFinished(a);

    private static string? Clip(string? text, int max)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        var trimmed = text.Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..(max - 1)].TrimEnd() + "…";
    }

    private static DateOnly VietnamToday() =>
        DateOnly.FromDateTime(TuteClass.Application.Common.Time.VietnamDateTime.ToLocalDateTime(DateTime.UtcNow));
}
