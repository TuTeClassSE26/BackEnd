using FluentAssertions;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.LearningPaths.Planning;
using TuteClass.Domain.Enums;
using Xunit;

namespace TuteClass.Application.UnitTests.Services.LearningPaths;

public sealed class LearningPathPlannerTests
{
    private static readonly DateOnly Monday = new(2026, 11, 16);

    private static PlannerLesson Lesson(string name, int knowledge = 3) =>
        new(Guid.NewGuid(), name, "Chương 1",
            Enumerable.Range(1, knowledge)
                .Select(i => new PlannerKnowledge(Guid.NewGuid(), $"{name} – KT {i}", $"Yêu cầu {i} của {name}"))
                .ToList());

    private static LessonMastery Mastery(Guid lessonId, (CognitiveLevel Level, int Count, decimal Percent)[] rows)
    {
        var byLevel = rows.ToDictionary(r => r.Level, r => new LevelTally(r.Count, r.Count * r.Percent / 100m, r.Count));
        var overall = new LevelTally(
            byLevel.Values.Sum(t => t.Count), byLevel.Values.Sum(t => t.Earned), byLevel.Values.Sum(t => t.Max));
        return new LessonMastery(lessonId, overall, byLevel);
    }

    private static PlannerInput Input(
        IReadOnlyList<PlannerLesson> lessons,
        IReadOnlyDictionary<Guid, LessonMastery>? mastery = null,
        decimal? average = 6.5m,
        int weeks = 2,
        int[]? weekdays = null,
        int minutes = 45,
        string goal = LearningPathGoals.Auto) =>
        new(lessons, mastery ?? new Dictionary<Guid, LessonMastery>(), average, average is null ? 0 : 8, goal,
            Monday, weeks, weekdays ?? [1, 3, 5], minutes);

    [Theory]
    [InlineData(null, 0, LearnerTiers.InsufficientData)]
    [InlineData(4.9, 5, LearnerTiers.Weak)]
    [InlineData(6.5, 5, LearnerTiers.Average)]
    [InlineData(8.0, 5, LearnerTiers.Strong)]
    public void ComputeTier_uses_score_bands(double? average, int graded, string expected) =>
        LearningPathPlanner.ComputeTier((decimal?)average, graded).Should().Be(expected);

    [Fact]
    public void ClassifyLesson_low_overall_is_remediate()
    {
        var id = Guid.NewGuid();
        var m = Mastery(id, [(CognitiveLevel.Understand, 4, 25m), (CognitiveLevel.Apply, 2, 50m)]);

        LearningPathPlanner.ClassifyLesson(m, LearnerTiers.Average, LearningPathGoals.Auto).Strategy
            .Should().Be(StageStrategies.Remediate);
    }

    [Fact]
    public void ClassifyLesson_recognize_gap_is_remediate_even_when_overall_is_fine()
    {
        var id = Guid.NewGuid();
        var m = Mastery(id, [(CognitiveLevel.Recognize, 2, 50m), (CognitiveLevel.Understand, 6, 90m)]);

        var result = LearningPathPlanner.ClassifyLesson(m, LearnerTiers.Strong, LearningPathGoals.Auto);

        result.Strategy.Should().Be(StageStrategies.Remediate);
        result.Reason.Should().Contain("hổng nền");
    }

    [Fact]
    public void ClassifyLesson_high_overall_and_apply_is_extend()
    {
        var id = Guid.NewGuid();
        var m = Mastery(id, [(CognitiveLevel.Understand, 4, 100m), (CognitiveLevel.Apply, 3, 80m)]);

        LearningPathPlanner.ClassifyLesson(m, LearnerTiers.Average, LearningPathGoals.Auto).Strategy
            .Should().Be(StageStrategies.Extend);
    }

    [Fact]
    public void ClassifyLesson_high_overall_but_weak_apply_is_consolidate()
    {
        var id = Guid.NewGuid();
        var m = Mastery(id, [(CognitiveLevel.Recognize, 6, 100m), (CognitiveLevel.Apply, 3, 33.3m)]);

        LearningPathPlanner.ClassifyLesson(m, LearnerTiers.Average, LearningPathGoals.Auto).Strategy
            .Should().Be(StageStrategies.Consolidate);
    }

    [Theory]
    [InlineData(LearnerTiers.Weak, StageStrategies.Remediate)]
    [InlineData(LearnerTiers.Average, StageStrategies.Consolidate)]
    [InlineData(LearnerTiers.Strong, StageStrategies.Extend)]
    [InlineData(LearnerTiers.InsufficientData, StageStrategies.Consolidate)]
    public void ClassifyLesson_without_data_falls_back_to_tier(string tier, string expected)
    {
        var result = LearningPathPlanner.ClassifyLesson(null, tier, LearningPathGoals.Auto);

        result.Strategy.Should().Be(expected);
        result.Reason.Should().Contain("Chưa đủ dữ liệu");
    }

    [Fact]
    public void Goal_reinforce_caps_extend_and_advance_never_lifts_remediate()
    {
        var id = Guid.NewGuid();
        var strong = Mastery(id, [(CognitiveLevel.Apply, 5, 100m)]);
        var weak = Mastery(id, [(CognitiveLevel.Apply, 5, 20m)]);
        var mid = Mastery(id, [(CognitiveLevel.Recognize, 5, 70m)]);

        LearningPathPlanner.ClassifyLesson(strong, LearnerTiers.Strong, LearningPathGoals.Reinforce).Strategy
            .Should().Be(StageStrategies.Consolidate);
        LearningPathPlanner.ClassifyLesson(weak, LearnerTiers.Weak, LearningPathGoals.Advance).Strategy
            .Should().Be(StageStrategies.Remediate);
        LearningPathPlanner.ClassifyLesson(mid, LearnerTiers.Average, LearningPathGoals.Advance).Strategy
            .Should().Be(StageStrategies.Extend);
    }

    [Fact]
    public void AllocateSessions_gives_every_lesson_one_and_shares_rest_by_weight()
    {
        var result = LearningPathPlanner.AllocateSessions([3, 2, 1], available: 9);

        result.Sum().Should().Be(9);
        result.Should().OnlyContain(x => x >= 1);
        result[0].Should().BeGreaterThan(result[1]);
        result[1].Should().BeGreaterThanOrEqualTo(result[2]);
    }

    [Fact]
    public void ScheduleDates_follow_weekdays()
    {
        var dates = LearningPathPlanner.ScheduleDates(Monday, [2, 4], 4);

        dates.Should().Equal(Monday.AddDays(1), Monday.AddDays(3), Monday.AddDays(8), Monday.AddDays(10));
    }

    [Fact]
    public void Build_uses_every_session_and_ends_with_final_test()
    {
        var lessons = new[] { Lesson("Bài A"), Lesson("Bài B") };

        var plan = LearningPathPlanner.Build(Input(lessons, weeks: 2, weekdays: [1, 3, 5]));

        plan.Stages.SelectMany(s => s.Sessions).Should().HaveCount(6);
        plan.Stages[^1].Strategy.Should().Be(StageStrategies.FinalTest);
        plan.Stages[^1].Sessions.Single().Activities.Single().Kind.Should().Be(LearningActivityKinds.FinalTest);
        plan.Stages.SelectMany(s => s.Sessions).Select(s => s.OrderIndex).Should().BeInAscendingOrder();
        plan.Stages.SelectMany(s => s.Sessions)
            .Should().OnlyContain(s => s.Activities.Sum(a => a.Minutes) == 45);
    }

    [Fact]
    public void Build_gives_remediate_lessons_more_sessions_than_extend_lessons()
    {
        var weak = Lesson("Yếu");
        var strong = Lesson("Giỏi");
        var mastery = new Dictionary<Guid, LessonMastery>
        {
            [weak.LessonNodeId] = Mastery(weak.LessonNodeId, [(CognitiveLevel.Recognize, 5, 20m)]),
            [strong.LessonNodeId] = Mastery(strong.LessonNodeId, [(CognitiveLevel.Apply, 5, 100m)])
        };

        var plan = LearningPathPlanner.Build(Input([weak, strong], mastery, weeks: 3, weekdays: [1, 3, 5]));

        var weakStage = plan.Stages.Single(s => s.Lesson?.LessonNodeId == weak.LessonNodeId);
        var strongStage = plan.Stages.Single(s => s.Lesson?.LessonNodeId == strong.LessonNodeId);
        weakStage.Strategy.Should().Be(StageStrategies.Remediate);
        strongStage.Strategy.Should().Be(StageStrategies.Extend);
        weakStage.Sessions.Count.Should().BeGreaterThan(strongStage.Sessions.Count);
    }

    [Fact]
    public void Remediate_and_extend_paths_differ_in_theory_levels_and_gates()
    {
        var lesson = Lesson("Bài");
        var weakMastery = new Dictionary<Guid, LessonMastery>
        {
            [lesson.LessonNodeId] = Mastery(lesson.LessonNodeId, [(CognitiveLevel.Recognize, 5, 20m)])
        };
        var strongMastery = new Dictionary<Guid, LessonMastery>
        {
            [lesson.LessonNodeId] = Mastery(lesson.LessonNodeId, [(CognitiveLevel.Apply, 5, 100m)])
        };

        var weak = LearningPathPlanner.Build(Input([lesson], weakMastery, weeks: 1, weekdays: [1, 3, 5]))
            .Stages[0].Sessions.SelectMany(s => s.Activities).ToList();
        var strong = LearningPathPlanner.Build(Input([lesson], strongMastery, weeks: 1, weekdays: [1, 3, 5]))
            .Stages[0].Sessions.SelectMany(s => s.Activities).ToList();

        weak.Should().Contain(a => a.Kind == LearningActivityKinds.Flashcard);
        weak.Should().Contain(a => a.Kind == LearningActivityKinds.Matching);
        weak.Where(a => a.Kind == LearningActivityKinds.Checkpoint).Should().OnlyContain(a => a.PassThresholdPercent == 70m && a.HintsAllowed == 0);
        weak.SelectMany(a => a.LevelCounts.Keys).Should().NotContain(CognitiveLevel.Apply);

        strong.Should().NotContain(a => a.Kind == LearningActivityKinds.Flashcard);
        strong.First().CanTestOut.Should().BeTrue();
        strong.Where(a => a.Kind == LearningActivityKinds.Checkpoint).Should().OnlyContain(a => a.PassThresholdPercent == 85m);
        strong.SelectMany(a => a.LevelCounts.Keys).Should().NotContain(CognitiveLevel.Recognize);
    }

    [Fact]
    public void Extend_lessons_end_every_session_with_a_challenge_and_advanced_paths_use_harder_tests()
    {
        var a = Lesson("A");
        var b = Lesson("B");
        var strong = new Dictionary<Guid, LessonMastery>
        {
            [a.LessonNodeId] = Mastery(a.LessonNodeId, [(CognitiveLevel.Apply, 5, 100m)]),
            [b.LessonNodeId] = Mastery(b.LessonNodeId, [(CognitiveLevel.Understand, 5, 90m)])
        };

        var plan = LearningPathPlanner.Build(Input([a, b], strong, average: 8.6m, weeks: 3, weekdays: [1, 3, 5]) with { IncludePreTest = true });
        plan.AdvancedTests.Should().BeTrue("every lesson is EXTEND");
        foreach (var stage in plan.Stages.Where(s => s.Strategy == StageStrategies.Extend))
        {
            var activities = stage.Sessions.SelectMany(s => s.Activities).ToList();
            activities.First().CanTestOut.Should().BeTrue();
            var challenges = activities.Where(x => x.IsChallenge).ToList();
            challenges.Should().HaveCount(stage.Sessions.Count, "one challenge per session");
            challenges.Should().OnlyContain(x => x.Kind == LearningActivityKinds.Quiz && x.Level == CognitiveLevel.ApplyHigh
                                                 && x.HintsAllowed == 0 && x.PassThresholdPercent == 0m
                                                 && x.Title.StartsWith("Thử thách"));
        }

        // Pre-test and final test share the harder blueprint, so both stay comparable.
        var pre = plan.Stages.First().Sessions[0].Activities[0];
        var final = plan.Stages.Last().Sessions[0].Activities[0];
        pre.Kind.Should().Be(LearningActivityKinds.PreTest);
        pre.LevelCounts.Should().BeEquivalentTo(final.LevelCounts);
        final.LevelCounts[CognitiveLevel.Apply].Should().BeGreaterThan(final.LevelCounts[CognitiveLevel.Understand]);
        final.LevelCounts.Should().ContainKey(CognitiveLevel.ApplyHigh, "advanced tests include Vận dụng cao");
        LearningPathPlanner.LevelLabel(CognitiveLevel.ApplyHigh).Should().Be("Vận dụng cao");
        CognitiveLevel.ApplyHigh.ToAssessmentGroup().Should().Be(CognitiveLevel.Apply, "dashboards keep three groups");
        plan.Rationale.Should().Contain("ma trận khó hơn");

        // A mixed path keeps the standard blueprint unless the teacher asks for the advanced goal.
        var weak = new Dictionary<Guid, LessonMastery>(strong)
        {
            [b.LessonNodeId] = Mastery(b.LessonNodeId, [(CognitiveLevel.Recognize, 5, 20m)])
        };
        LearningPathPlanner.Build(Input([a, b], weak, weeks: 3)).AdvancedTests.Should().BeFalse();
        LearningPathPlanner.Build(Input([a, b], weak, weeks: 3, goal: LearningPathGoals.Advance)).AdvancedTests.Should().BeTrue();
        LearningPathPlanner.IsAdvanced(LearningPathGoals.Auto, []).Should().BeFalse();
    }

    [Fact]
    public void Build_rejects_schedule_that_cannot_hold_lessons()
    {
        var lessons = new[] { Lesson("A"), Lesson("B"), Lesson("C") };

        var act = () => LearningPathPlanner.Build(Input(lessons, weeks: 1, weekdays: [1, 3]));

        act.Should().Throw<ArgumentException>().WithMessage("*cần ít nhất 4 buổi*");
    }

    [Fact]
    public void MixCounts_respects_percentages_and_total()
    {
        var counts = LearningPathPlanner.MixCounts(45, LearningPathPlanner.FinalTestMixPercent);

        counts.Keys.Should().BeEquivalentTo([CognitiveLevel.Recognize, CognitiveLevel.Understand, CognitiveLevel.Apply]);
        counts[CognitiveLevel.Understand].Should().BeGreaterThanOrEqualTo(counts[CognitiveLevel.Recognize]);
    }

    [Fact]
    public void MasteryBuilder_groups_by_lesson_and_level_and_skips_blank_or_unconfirmed()
    {
        var lessonId = Guid.NewGuid();
        AssessmentQuestionInput Q(decimal earned, bool attempted, bool include, CognitiveLevel level) =>
            new(Guid.NewGuid(), Guid.NewGuid(), 1m, earned, attempted, include, Guid.NewGuid(), "KT", lessonId, "Bài",
                Guid.NewGuid(), "Chương", level, null, null, false, false);

        var result = LearningMasteryBuilder.ByLesson(
        [
            Q(1m, true, true, CognitiveLevel.Recognize),
            Q(0m, true, true, CognitiveLevel.Recognize),
            Q(1m, true, true, CognitiveLevel.Apply),
            Q(0m, false, true, CognitiveLevel.Apply),
            Q(1m, true, false, CognitiveLevel.Apply)
        ]);

        var m = result[lessonId];
        m.Overall.Count.Should().Be(3);
        m.Level(CognitiveLevel.Recognize).Percent.Should().Be(50m);
        m.Level(CognitiveLevel.Apply).Percent.Should().Be(100m);
    }
}
