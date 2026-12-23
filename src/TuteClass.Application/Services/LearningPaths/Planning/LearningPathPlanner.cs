using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.LearningPaths.Planning;

/// <summary>
/// Pure, deterministic planner ("Backend làm toán"). Same input → same plan. No I/O, no AI.
/// <list type="number">
/// <item>Classify every lesson into REMEDIATE / CONSOLIDATE / EXTEND from mastery numbers.</item>
/// <item>Share the sessions (weeks × weekdays) between lessons by strategy weight; the last session is the final test.</item>
/// <item>Fill every session with activities from a template that depends on the strategy and the session position.</item>
/// <item>Size each activity (questions / cards) from the minutes it gets.</item>
/// </list>
/// The rules are documented in BackEnd/docs/LEARNING_PATH.md — keep both in sync.
/// </summary>
public static class LearningPathPlanner
{
    public const int MinQuestionsForLabel = 3;
    public const decimal RemediateBelowPercent = 50m;
    public const decimal RecognizeGapBelowPercent = 60m;
    public const int MinLevelQuestions = 2;
    public const decimal ExtendFromPercent = 80m;
    public const decimal ExtendApplyFromPercent = 70m;

    public const decimal TierWeakBelowOn10 = 5.0m;
    public const decimal TierStrongFromOn10 = 8.0m;

    public const int MinSessionMinutes = 15;
    public const int MaxSessionMinutes = 180;
    public const int MaxWeeks = 26;
    public const int MaxLessons = 20;
    public const int MaxItemsPerActivity = 30;

    private const decimal FlashcardMinutesPerCard = 1.0m;


    public static readonly IReadOnlyDictionary<CognitiveLevel, decimal> MinutesPerQuestion =
        new Dictionary<CognitiveLevel, decimal>
        {
            [CognitiveLevel.Recognize] = 1.5m,
            [CognitiveLevel.Understand] = 2.5m,
            [CognitiveLevel.Apply] = 4.0m,
            [CognitiveLevel.ApplyHigh] = 6.0m
        };

    public static readonly IReadOnlyDictionary<string, StrategyProfile> Profiles =
        new Dictionary<string, StrategyProfile>
        {
            [StageStrategies.Remediate] = new(
                StageStrategies.Remediate, SessionWeight: 3, PassThresholdPercent: 70m, MaxAttempts: 3,
                HintsAllowed: 3, FlashcardsPerKnowledge: 2,
                Mix(recognize: 60, understand: 40, apply: 0)),
            [StageStrategies.Consolidate] = new(
                StageStrategies.Consolidate, SessionWeight: 2, PassThresholdPercent: 80m, MaxAttempts: 2,
                HintsAllowed: 1, FlashcardsPerKnowledge: 1,
                Mix(recognize: 20, understand: 40, apply: 40)),
            [StageStrategies.Extend] = new(
                StageStrategies.Extend, SessionWeight: 1, PassThresholdPercent: 85m, MaxAttempts: 2,
                HintsAllowed: 0, FlashcardsPerKnowledge: 1,
                Mix(recognize: 0, understand: 30, apply: 50, applyHigh: 20))
        };

    /// <summary>Same blueprint for every student so that two final tests can be compared.</summary>
    public static readonly IReadOnlyDictionary<CognitiveLevel, int> FinalTestMixPercent =
        Mix(recognize: 30, understand: 40, apply: 30);

    /// <summary>
    /// Pre-test / final test of an advanced path: strong students score ~100% on the standard blueprint both times
    /// (ceiling effect), so their tests lean on Vận dụng to show progress. Both tests of a path use the same one.
    /// </summary>
    public static readonly IReadOnlyDictionary<CognitiveLevel, int> AdvancedTestMixPercent =
        Mix(recognize: 10, understand: 30, apply: 40, applyHigh: 20);

    public static IReadOnlyDictionary<CognitiveLevel, int> TestMix(bool advanced) =>
        advanced ? AdvancedTestMixPercent : FinalTestMixPercent;

    /// <summary>A path is advanced when the teacher asks for it, or when every lesson is EXTEND.</summary>
    public static bool IsAdvanced(string goal, IReadOnlyCollection<string> lessonStrategies) =>
        goal == LearningPathGoals.Advance
        || (lessonStrategies.Count > 0 && lessonStrategies.All(s => s == StageStrategies.Extend));

    // ── Classification ──────────────────────────────────────────────────────

    public static string ComputeTier(decimal? averageOn10, int gradedAssignmentCount)
    {
        if (gradedAssignmentCount <= 0 || averageOn10 is null)
            return LearnerTiers.InsufficientData;
        if (averageOn10 < TierWeakBelowOn10)
            return LearnerTiers.Weak;
        return averageOn10 >= TierStrongFromOn10 ? LearnerTiers.Strong : LearnerTiers.Average;
    }

    public static LessonClassification ClassifyLesson(LessonMastery? mastery, string learnerTier, string goal)
    {
        var raw = ClassifyFromData(mastery, learnerTier);
        var strategy = ApplyGoal(raw.Strategy, goal);
        var reason = strategy == raw.Strategy
            ? raw.Reason
            : $"{raw.Reason}; điều chỉnh theo mục tiêu {GoalLabel(goal)}";
        return raw with { Strategy = strategy, Reason = reason };
    }

    private static LessonClassification ClassifyFromData(LessonMastery? mastery, string learnerTier)
    {
        var overall = mastery?.Overall ?? LevelTally.Empty;
        if (overall.Count < MinQuestionsForLabel || overall.Percent is null)
        {
            var fallback = learnerTier switch
            {
                LearnerTiers.Weak => StageStrategies.Remediate,
                LearnerTiers.Strong => StageStrategies.Extend,
                _ => StageStrategies.Consolidate
            };
            return new LessonClassification(
                fallback,
                $"Chưa đủ dữ liệu bài này ({overall.Count} câu), dựa theo học lực chung",
                overall.Percent,
                overall.Count);
        }

        var percent = overall.Percent.Value;
        var recognize = mastery!.Level(CognitiveLevel.Recognize);
        var apply = mastery.Level(CognitiveLevel.Apply);

        if (percent < RemediateBelowPercent)
            return new(StageStrategies.Remediate, $"Đạt {Fmt(percent)}% trên {overall.Count} câu", percent, overall.Count);

        if (recognize.Count >= MinLevelQuestions && recognize.Percent < RecognizeGapBelowPercent)
            return new(
                StageStrategies.Remediate,
                $"Nhận biết chỉ đạt {Fmt(recognize.Percent!.Value)}% trên {recognize.Count} câu (hổng nền)",
                percent,
                overall.Count);

        var applyOk = apply.Count < MinLevelQuestions || apply.Percent >= ExtendApplyFromPercent;
        if (percent >= ExtendFromPercent && applyOk)
            return new(StageStrategies.Extend, $"Đạt {Fmt(percent)}% trên {overall.Count} câu", percent, overall.Count);

        var detail = apply.Count >= MinLevelQuestions && apply.Percent is { } applyPercent
            ? $"; Vận dụng {Fmt(applyPercent)}% trên {apply.Count} câu"
            : string.Empty;
        return new(StageStrategies.Consolidate, $"Đạt {Fmt(percent)}% trên {overall.Count} câu{detail}", percent, overall.Count);
    }

    private static string ApplyGoal(string strategy, string goal) => goal switch
    {
        LearningPathGoals.Reinforce when strategy == StageStrategies.Extend => StageStrategies.Consolidate,
        LearningPathGoals.Advance when strategy == StageStrategies.Consolidate => StageStrategies.Extend,
        _ => strategy
    };

    // ── Plan ────────────────────────────────────────────────────────────────

    /// <exception cref="ArgumentException">When the schedule cannot hold the lessons.</exception>
    public static PlannedPath Build(PlannerInput input)
    {
        Validate(input);

        var tier = ComputeTier(input.AverageScoreOn10, input.GradedAssignmentCount);
        var classified = input.Lessons
            .Select(lesson =>
            {
                input.Mastery.TryGetValue(lesson.LessonNodeId, out var mastery);
                return (Lesson: lesson, Class: ClassifyLesson(mastery, tier, input.Goal));
            })
            .ToList();

        var advanced = IsAdvanced(input.Goal, classified.Select(c => c.Class.Strategy).ToList());
        var dates = ScheduleDates(input.StartDate, input.Weekdays, input.Weeks * input.Weekdays.Count);
        // The pre-test needs its own session; silently dropped when the schedule is too short for it.
        var hasPreTest = input.IncludePreTest && dates.Count >= classified.Count + 2;
        var sessionsPerLesson = AllocateSessions(
            classified.Select(c => Profiles[c.Class.Strategy].SessionWeight).ToList(),
            dates.Count - 1 - (hasPreTest ? 1 : 0));

        var stages = new List<PlannedStage>();
        var sessionCursor = 0;
        if (hasPreTest)
        {
            var preDate = dates[0];
            sessionCursor = 1;
            stages.Add(new PlannedStage(
                1,
                null,
                "Kiểm tra đầu vào",
                null,
                StageStrategies.PreTest,
                null,
                0,
                advanced
                    ? "Cùng ma trận nâng cao với bài tổng kết; kết quả dùng để điều chỉnh chiến lược từng bài"
                    : "Cùng ma trận với bài tổng kết; kết quả dùng để điều chỉnh chiến lược từng bài",
                [
                    new PlannedSession(
                        1,
                        WeekIndexOf(input.StartDate, preDate),
                        preDate,
                        input.SessionMinutes,
                        "Buổi 1: Kiểm tra đầu vào",
                        "Làm bài kiểm tra ngắn để lộ trình vừa sức với em",
                        [BuildPreTest(input.SessionMinutes, advanced)])
                ]));
        }

        for (var i = 0; i < classified.Count; i++)
        {
            var (lesson, classification) = classified[i];
            var sessions = new List<PlannedSession>();
            for (var position = 0; position < sessionsPerLesson[i]; position++)
            {
                var date = dates[sessionCursor];
                sessionCursor++;
                var activities = BuildLessonSession(
                    lesson, classification.Strategy, position, sessionsPerLesson[i], input.SessionMinutes);
                sessions.Add(new PlannedSession(
                    sessionCursor,
                    WeekIndexOf(input.StartDate, date),
                    date,
                    input.SessionMinutes,
                    $"Buổi {sessionCursor}: {lesson.Name}",
                    SessionGoal(classification.Strategy, lesson.Name),
                    activities));
            }

            stages.Add(new PlannedStage(
                stages.Count + 1,
                lesson,
                lesson.Name,
                lesson.ChapterName,
                classification.Strategy,
                classification.Percent,
                classification.QuestionCount,
                classification.Reason,
                sessions));
        }

        var finalDate = dates[sessionCursor];
        stages.Add(new PlannedStage(
            stages.Count + 1,
            null,
            "Kiểm tra tổng kết",
            null,
            StageStrategies.FinalTest,
            null,
            0,
            "So sánh với dữ liệu đầu vào để đánh giá mức cải thiện",
            [
                new PlannedSession(
                    sessionCursor + 1,
                    WeekIndexOf(input.StartDate, finalDate),
                    finalDate,
                    input.SessionMinutes,
                    $"Buổi {sessionCursor + 1}: Kiểm tra tổng kết",
                    "Làm bài kiểm tra tổng hợp các bài đã học trong lộ trình",
                    [BuildFinalTest(input.SessionMinutes, advanced)])
            ]));

        return new PlannedPath(
            tier, BuildRationale(tier, input, classified.Select(c => c.Class).ToList(), hasPreTest, advanced), stages, hasPreTest,
            advanced);
    }

    public static void Validate(PlannerInput input)
    {
        if (input.Lessons.Count == 0)
            throw new ArgumentException("Cần chọn ít nhất một bài học.");
        if (input.Lessons.Count > MaxLessons)
            throw new ArgumentException($"Tối đa {MaxLessons} bài học cho một lộ trình.");
        if (input.Weeks is < 1 or > MaxWeeks)
            throw new ArgumentException($"Số tuần phải từ 1 đến {MaxWeeks}.");
        if (input.Weekdays.Count == 0 || input.Weekdays.Any(d => d is < 1 or > 7)
            || input.Weekdays.Distinct().Count() != input.Weekdays.Count)
            throw new ArgumentException("Thứ học trong tuần không hợp lệ (1 = Thứ 2 … 7 = Chủ nhật, không trùng).");
        if (input.SessionMinutes is < MinSessionMinutes or > MaxSessionMinutes)
            throw new ArgumentException($"Thời lượng một buổi phải từ {MinSessionMinutes} đến {MaxSessionMinutes} phút.");
        if (!LearningPathGoals.All.Contains(input.Goal))
            throw new ArgumentException("Mục tiêu lộ trình không hợp lệ.");

        var totalSessions = input.Weeks * input.Weekdays.Count;
        // The pre-test is optional: Build drops it when there is no room, so it is not part of this minimum.
        if (totalSessions < input.Lessons.Count + 1)
            throw new ArgumentException(
                $"Lịch có {totalSessions} buổi, cần ít nhất {input.Lessons.Count + 1} buổi "
                + $"({input.Lessons.Count} bài + 1 buổi kiểm tra tổng kết). Hãy tăng số tuần/số buổi hoặc bớt bài.");
    }

    /// <summary>Every lesson gets ≥ 1 session; the rest is shared by weight with the largest-remainder method.</summary>
    public static IReadOnlyList<int> AllocateSessions(IReadOnlyList<int> weights, int available)
    {
        var result = weights.Select(_ => 1).ToArray();
        var extra = available - weights.Count;
        if (extra <= 0)
            return result;

        var totalWeight = weights.Sum();
        var quotas = weights.Select(w => (decimal)extra * w / totalWeight).ToArray();
        var floors = quotas.Select(q => (int)Math.Floor(q)).ToArray();
        for (var i = 0; i < result.Length; i++)
            result[i] += floors[i];

        var left = extra - floors.Sum();
        foreach (var index in Enumerable.Range(0, quotas.Length)
                     .OrderByDescending(i => quotas[i] - floors[i])
                     .ThenByDescending(i => weights[i])
                     .ThenBy(i => i)
                     .Take(left))
        {
            result[index]++;
        }

        return result;
    }

    public static IReadOnlyList<DateOnly> ScheduleDates(DateOnly start, IReadOnlyList<int> weekdays, int count)
    {
        var dates = new List<DateOnly>(count);
        var day = start;
        while (dates.Count < count)
        {
            if (weekdays.Contains(IsoWeekday(day)))
                dates.Add(day);
            day = day.AddDays(1);
        }

        return dates;
    }

    public static int IsoWeekday(DateOnly date) => date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek;

    private static int WeekIndexOf(DateOnly start, DateOnly date) => (date.DayNumber - start.DayNumber) / 7 + 1;

    // ── Session templates ───────────────────────────────────────────────────

    private enum SessionPosition { Single, First, Middle, Last }

    private sealed record Slot(string Kind, CognitiveLevel? Level, int SharePercent, bool TestOut = false, bool Challenge = false);

    /// <summary>
    /// Vận dụng cao set of an EXTEND lesson, kept when the student tests out of the practice. When the bank has too few
    /// Vận dụng cao questions, picking falls back to Vận dụng (adjacent level), then the AI fills the rest.
    /// </summary>
    private static Slot ChallengeSlot(int share) => new(LearningActivityKinds.Quiz, CognitiveLevel.ApplyHigh, share, Challenge: true);

    private static IReadOnlyList<Slot> Template(string strategy, SessionPosition position, bool canMatch)
    {
        var matchOrRecognize = canMatch
            ? new Slot(LearningActivityKinds.Matching, null, 20)
            : new Slot(LearningActivityKinds.Quiz, CognitiveLevel.Recognize, 20);

        return (strategy, position) switch
        {
            (StageStrategies.Remediate, SessionPosition.Single) =>
            [
                new(LearningActivityKinds.Flashcard, null, 35),
                new(LearningActivityKinds.Quiz, CognitiveLevel.Recognize, 30),
                new(LearningActivityKinds.Checkpoint, null, 35)
            ],
            (StageStrategies.Remediate, SessionPosition.First) =>
            [
                new(LearningActivityKinds.Flashcard, null, 40),
                matchOrRecognize,
                new(LearningActivityKinds.Quiz, CognitiveLevel.Recognize, 40)
            ],
            (StageStrategies.Remediate, SessionPosition.Middle) =>
            [
                new(LearningActivityKinds.Flashcard, null, 15),
                new(LearningActivityKinds.Quiz, CognitiveLevel.Recognize, 40),
                new(LearningActivityKinds.Quiz, CognitiveLevel.Understand, 45)
            ],
            (StageStrategies.Remediate, SessionPosition.Last) =>
            [
                new(LearningActivityKinds.Quiz, CognitiveLevel.Understand, 50),
                new(LearningActivityKinds.Checkpoint, null, 50)
            ],
            (StageStrategies.Consolidate, SessionPosition.Single) =>
            [
                new(LearningActivityKinds.Flashcard, null, 20),
                new(LearningActivityKinds.Quiz, CognitiveLevel.Understand, 40),
                new(LearningActivityKinds.Checkpoint, null, 40)
            ],
            (StageStrategies.Consolidate, SessionPosition.First) =>
            [
                new(LearningActivityKinds.Flashcard, null, 20),
                new(LearningActivityKinds.Quiz, CognitiveLevel.Understand, 40),
                new(LearningActivityKinds.Quiz, CognitiveLevel.Apply, 40)
            ],
            (StageStrategies.Consolidate, SessionPosition.Middle) =>
            [
                new(LearningActivityKinds.Quiz, CognitiveLevel.Understand, 40),
                new(LearningActivityKinds.Quiz, CognitiveLevel.Apply, 60)
            ],
            (StageStrategies.Consolidate, SessionPosition.Last) =>
            [
                new(LearningActivityKinds.Quiz, CognitiveLevel.Apply, 50),
                new(LearningActivityKinds.Checkpoint, null, 50)
            ],
            // EXTEND = curriculum compacting: a test-out first; passing it skips the practice and the closing checkpoint
            // (the student already masters them) but never the challenge sets, which are what an advanced path adds.
            (StageStrategies.Extend, SessionPosition.Single) =>
            [
                new(LearningActivityKinds.Checkpoint, null, 35, TestOut: true),
                new(LearningActivityKinds.Quiz, CognitiveLevel.Apply, 30),
                ChallengeSlot(35)
            ],
            (StageStrategies.Extend, SessionPosition.First) =>
            [
                new(LearningActivityKinds.Checkpoint, null, 35, TestOut: true),
                new(LearningActivityKinds.Quiz, CognitiveLevel.Apply, 35),
                ChallengeSlot(30)
            ],
            (StageStrategies.Extend, SessionPosition.Middle) =>
            [
                new(LearningActivityKinds.Quiz, CognitiveLevel.Apply, 40),
                ChallengeSlot(60)
            ],
            (StageStrategies.Extend, SessionPosition.Last) =>
            [
                ChallengeSlot(40),
                new(LearningActivityKinds.Checkpoint, null, 60)
            ],
            _ => throw new ArgumentOutOfRangeException(nameof(strategy), strategy, "Unknown strategy")
        };
    }

    /// <summary>Activities of the <paramref name="position"/>-th session (0-based) of a lesson stage.</summary>
    public static IReadOnlyList<PlannedActivity> BuildLessonSession(
        PlannerLesson lesson, string strategy, int position, int sessionCount, int sessionMinutes)
    {
        var where = sessionCount == 1 ? SessionPosition.Single
            : position == 0 ? SessionPosition.First
            : position == sessionCount - 1 ? SessionPosition.Last
            : SessionPosition.Middle;
        var slots = Template(strategy, where, canMatch: lesson.Knowledge.Count >= 2);
        var minutes = SplitMinutes(sessionMinutes, slots.Select(s => s.SharePercent).ToList());
        var profile = Profiles[strategy];

        return slots.Select((slot, index) => BuildActivity(lesson, profile, slot, minutes[index], where)).ToList();
    }

    private static PlannedActivity BuildActivity(
        PlannerLesson lesson, StrategyProfile profile, Slot slot, int minutes, SessionPosition position)
    {
        var noLevels = new Dictionary<CognitiveLevel, int>();
        switch (slot.Kind)
        {
            case LearningActivityKinds.Flashcard:
            {
                var byMinutes = Math.Max(1, (int)Math.Floor(minutes / FlashcardMinutesPerCard));
                var wanted = Math.Max(1, lesson.Knowledge.Count * profile.FlashcardsPerKnowledge);
                var cards = Math.Min(Math.Min(wanted, byMinutes), MaxItemsPerActivity);
                var review = position == SessionPosition.Middle;
                return new PlannedActivity(
                    slot.Kind,
                    review ? $"Ôn lại thẻ: {lesson.Name}" : $"Ôn lý thuyết: {lesson.Name}",
                    "Lật từng thẻ, tự nhớ lại trước khi xem mặt sau. Đánh dấu thẻ đã nhớ.",
                    null, minutes, cards, noLevels, 0m, 1, 0, false, 10);
            }
            case LearningActivityKinds.Matching:
            {
                var pairs = Math.Min(lesson.Knowledge.Count, 6);
                return new PlannedActivity(
                    slot.Kind,
                    $"Nối khái niệm: {lesson.Name}",
                    "Nối mỗi kiến thức với yêu cầu/định nghĩa tương ứng.",
                    null, minutes, pairs, noLevels, 0m, profile.MaxAttempts, 0, false, 15);
            }
            case LearningActivityKinds.Quiz when slot.Challenge:
            {
                var level = slot.Level!.Value;
                var count = QuestionCount(minutes, MinutesPerQuestion[level]);
                return new PlannedActivity(
                    slot.Kind,
                    $"Thử thách: {lesson.Name}",
                    $"{count} câu {LevelLabel(level)}: nhiều bước, không theo mẫu, không có gợi ý. Không bắt buộc đạt, nhưng mỗi câu đúng là một bước vượt chuẩn của bài.",
                    level, minutes, count, new Dictionary<CognitiveLevel, int> { [level] = count },
                    0m, profile.MaxAttempts, 0, false, 40, IsChallenge: true);
            }
            case LearningActivityKinds.Quiz:
            {
                var level = slot.Level!.Value;
                var count = QuestionCount(minutes, MinutesPerQuestion[level]);
                return new PlannedActivity(
                    slot.Kind,
                    $"Luyện {LevelLabel(level)}: {lesson.Name}",
                    $"{count} câu mức {LevelLabel(level)}. Được dùng tối đa {profile.HintsAllowed} gợi ý.",
                    level, minutes, count, new Dictionary<CognitiveLevel, int> { [level] = count },
                    0m, profile.MaxAttempts, profile.HintsAllowed, false, 20);
            }
            case LearningActivityKinds.Checkpoint:
            {
                var levelCounts = MixCounts(minutes, profile.CheckpointMixPercent);
                var count = levelCounts.Values.Sum();
                var title = slot.TestOut
                    ? $"Kiểm tra trước: {lesson.Name}"
                    : $"Kiểm tra chặng: {lesson.Name}";
                var instructions = slot.TestOut
                    ? $"Đạt từ {Fmt(profile.PassThresholdPercent)}% thì bỏ qua phần luyện tập, vào thẳng phần Thử thách."
                    : $"Cần đạt {Fmt(profile.PassThresholdPercent)}% để mở chặng tiếp theo. Tối đa {profile.MaxAttempts} lần làm.";
                return new PlannedActivity(
                    slot.Kind, title, instructions, null, minutes, count, levelCounts,
                    profile.PassThresholdPercent, profile.MaxAttempts, 0, slot.TestOut, 40);
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(slot), slot.Kind, "Unknown activity kind");
        }
    }

    /// <summary>
    /// Extra session inserted after a failed checkpoint: short card review, a quiz one level lower than the stage
    /// usually targets, then a new checkpoint with fresh questions.
    /// </summary>
    public static IReadOnlyList<PlannedActivity> BuildRemedialSession(PlannerLesson lesson, string strategy, int minutes)
    {
        var profile = Profiles[strategy];
        var level = strategy == StageStrategies.Extend ? CognitiveLevel.Understand : CognitiveLevel.Recognize;
        var split = SplitMinutes(minutes, [20, 35, 45]);
        var review = BuildActivity(lesson, profile, new Slot(LearningActivityKinds.Flashcard, null, 20), split[0], SessionPosition.Middle);
        var quiz = BuildActivity(lesson, profile, new Slot(LearningActivityKinds.Quiz, level, 35), split[1], SessionPosition.Middle);
        var check = BuildActivity(lesson, profile, new Slot(LearningActivityKinds.Checkpoint, null, 45), split[2], SessionPosition.Last);
        return
        [
            review with { Title = $"Ôn lại trọng tâm: {lesson.Name}" },
            quiz with { Title = $"Luyện bù {LevelLabel(level)}: {lesson.Name}", HintsAllowed = Math.Max(1, quiz.HintsAllowed) },
            check with { Title = $"Kiểm tra lại: {lesson.Name}" }
        ];
    }

    public static PlannedActivity BuildPreTest(int minutes, bool advanced = false)
    {
        var levelCounts = MixCounts(minutes, TestMix(advanced));
        var count = levelCounts.Values.Sum();
        return new PlannedActivity(
            LearningActivityKinds.PreTest,
            "Bài kiểm tra đầu vào",
            $"{count} câu tổng hợp, không gợi ý, làm một lần. Không tính điểm, chỉ để điều chỉnh lộ trình cho vừa sức.",
            null, minutes, count, levelCounts, 0m, 1, 0, false, 50);
    }

    private static PlannedActivity BuildFinalTest(int minutes, bool advanced)
    {
        var levelCounts = MixCounts(minutes, TestMix(advanced));
        var count = levelCounts.Values.Sum();
        return new PlannedActivity(
            LearningActivityKinds.FinalTest,
            "Bài kiểm tra tổng kết",
            $"{count} câu tổng hợp các bài trong lộ trình. Làm một lần, không gợi ý.",
            null, minutes, count, levelCounts, 0m, 1, 0, false, 100);
    }

    private static int QuestionCount(int minutes, decimal minutesPerQuestion) =>
        Math.Clamp((int)Math.Floor(minutes / minutesPerQuestion), 2, MaxItemsPerActivity);

    /// <summary>Split <paramref name="minutes"/> by level percentages; at least 3 questions in total.</summary>
    public static IReadOnlyDictionary<CognitiveLevel, int> MixCounts(
        int minutes, IReadOnlyDictionary<CognitiveLevel, int> mixPercent)
    {
        var used = mixPercent.Where(kv => kv.Value > 0).OrderBy(kv => kv.Key).ToList();
        var weightedMinutes = used.Sum(kv => MinutesPerQuestion[kv.Key] * kv.Value) / used.Sum(kv => kv.Value);
        var total = Math.Clamp((int)Math.Floor(minutes / weightedMinutes), 3, MaxItemsPerActivity);
        return Distribute(total, mixPercent);
    }

    /// <summary>Splits <paramref name="total"/> questions by level percentages (largest remainder).</summary>
    public static IReadOnlyDictionary<CognitiveLevel, int> Distribute(
        int total, IReadOnlyDictionary<CognitiveLevel, int> mixPercent)
    {
        var used = mixPercent.Where(kv => kv.Value > 0).OrderBy(kv => kv.Key).ToList();
        if (total <= 0 || used.Count == 0)
            return new Dictionary<CognitiveLevel, int>();
        var sum = used.Sum(kv => kv.Value);
        var quotas = used.Select(kv => (Level: kv.Key, Quota: (decimal)total * kv.Value / sum)).ToList();
        var counts = quotas.ToDictionary(q => q.Level, q => (int)Math.Floor(q.Quota));
        var left = total - counts.Values.Sum();
        foreach (var q in quotas.OrderByDescending(q => q.Quota - Math.Floor(q.Quota)).ThenBy(q => q.Level).Take(left))
            counts[q.Level]++;

        return counts.Where(kv => kv.Value > 0).ToDictionary(kv => kv.Key, kv => kv.Value);
    }

    private static IReadOnlyList<int> SplitMinutes(int total, IReadOnlyList<int> shares)
    {
        var result = shares.Select(s => (int)Math.Floor(total * s / 100m)).ToArray();
        result[^1] += total - result.Sum();
        return result;
    }

    // ── Text ────────────────────────────────────────────────────────────────

    public static string LevelLabel(CognitiveLevel level) => level switch
    {
        CognitiveLevel.Recognize => "Nhận biết",
        CognitiveLevel.Understand => "Thông hiểu",
        CognitiveLevel.Apply => "Vận dụng",
        CognitiveLevel.ApplyHigh => "Vận dụng cao",
        _ => level.ToString()
    };

    public static string StrategyLabel(string strategy) => strategy switch
    {
        StageStrategies.Remediate => "Lấp lỗ hổng",
        StageStrategies.Consolidate => "Củng cố",
        StageStrategies.Extend => "Nâng cao",
        StageStrategies.FinalTest => "Kiểm tra tổng kết",
        _ => strategy
    };

    public static string TierLabel(string tier) => tier switch
    {
        LearnerTiers.Weak => "Cần hỗ trợ",
        LearnerTiers.Average => "Trung bình – Khá",
        LearnerTiers.Strong => "Giỏi",
        _ => "Chưa đủ dữ liệu"
    };

    private static string GoalLabel(string goal) => goal switch
    {
        LearningPathGoals.Reinforce => "củng cố",
        LearningPathGoals.Advance => "nâng cao",
        _ => "tự động"
    };

    public static string SessionGoal(string strategy, string lesson) => strategy switch
    {
        StageStrategies.Remediate => $"Lấp lỗ hổng kiến thức nền của bài {lesson}",
        StageStrategies.Extend => $"Thử thách vận dụng bài {lesson}",
        _ => $"Củng cố và luyện vận dụng bài {lesson}"
    };

    private static string BuildRationale(
        string tier, PlannerInput input, IReadOnlyList<LessonClassification> classes, bool hasPreTest, bool advanced)
    {
        var average = input.AverageScoreOn10 is { } avg
            ? $"điểm TB {Fmt(avg)}/10 trên {input.GradedAssignmentCount} bài"
            : "chưa có bài đã chấm";
        int CountOf(string s) => classes.Count(c => c.Strategy == s);
        return $"Học lực chung: {TierLabel(tier)} ({average}). "
               + $"{CountOf(StageStrategies.Remediate)} bài lấp lỗ hổng, "
               + $"{CountOf(StageStrategies.Consolidate)} bài củng cố, "
               + $"{CountOf(StageStrategies.Extend)} bài nâng cao. "
               + "Bài lấp lỗ hổng được nhiều buổi hơn; buổi cuối là bài kiểm tra tổng kết để so sánh với dữ liệu đầu vào."
               + (hasPreTest
                   ? " Buổi đầu có bài kiểm tra đầu vào cùng ma trận với bài tổng kết; hệ thống sẽ điều chỉnh chiến lược theo kết quả này."
                   : string.Empty)
               + (CountOf(StageStrategies.Extend) > 0
                   ? " Bài nâng cao bắt đầu bằng bài kiểm tra trước: đạt thì bỏ qua phần luyện tập và vào thẳng phần Thử thách."
                   : string.Empty)
               + (advanced
                   ? " Lộ trình nâng cao: bài đầu vào và tổng kết dùng ma trận khó hơn (10% Nhận biết, 30% Thông hiểu, 40% Vận dụng, 20% Vận dụng cao) để thấy được tiến bộ của học sinh khá giỏi."
                   : string.Empty);
    }

    private static string Fmt(decimal value) => value.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);

    private static IReadOnlyDictionary<CognitiveLevel, int> Mix(int recognize, int understand, int apply, int applyHigh = 0) =>
        new Dictionary<CognitiveLevel, int>
        {
            [CognitiveLevel.Recognize] = recognize,
            [CognitiveLevel.Understand] = understand,
            [CognitiveLevel.Apply] = apply,
            [CognitiveLevel.ApplyHigh] = applyHigh
        };
}
