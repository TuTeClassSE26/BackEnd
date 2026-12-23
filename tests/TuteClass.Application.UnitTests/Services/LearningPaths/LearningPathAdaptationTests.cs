using FluentAssertions;
using TuteClass.Application.Services.LearningPaths;
using TuteClass.Application.Services.LearningPaths.Content;
using TuteClass.Application.Services.LearningPaths.Models;
using TuteClass.Application.Services.LearningPaths.Planning;
using TuteClass.Domain.Entities.LearningPaths;
using TuteClass.Domain.Enums;
using Xunit;

namespace TuteClass.Application.UnitTests.Services.LearningPaths;

public sealed class LearningPathAdaptationTests
{
    private static readonly DateOnly Monday = new(2026, 11, 16);

    private static PlannerLesson Lesson(string name, int knowledge = 3) =>
        new(Guid.NewGuid(), name, "Chương 1",
            Enumerable.Range(1, knowledge).Select(i => new PlannerKnowledge(Guid.NewGuid(), $"{name} {i}", $"YC {i}")).ToList());

    private static PlannerInput Input(IReadOnlyList<PlannerLesson> lessons, int weeks, int[] weekdays, bool preTest) =>
        new(lessons, new Dictionary<Guid, LessonMastery>(), 6m, 4, LearningPathGoals.Auto, Monday, weeks, weekdays, 45, preTest);

    // ── Planner: pre-test ───────────────────────────────────────────────────

    [Fact]
    public void PreTest_is_first_stage_with_final_test_blueprint()
    {
        var plan = LearningPathPlanner.Build(Input([Lesson("A"), Lesson("B")], 2, [1, 3, 5], preTest: true));

        plan.HasPreTest.Should().BeTrue();
        plan.Stages[0].Strategy.Should().Be(StageStrategies.PreTest);
        var pre = plan.Stages[0].Sessions.Single().Activities.Single();
        var final = plan.Stages[^1].Sessions.Single().Activities.Single();
        pre.Kind.Should().Be(LearningActivityKinds.PreTest);
        pre.LevelCounts.Should().BeEquivalentTo(final.LevelCounts, "pre and post must share one blueprint");
        pre.MaxAttempts.Should().Be(1);
        plan.Stages.SelectMany(s => s.Sessions).Select(s => s.OrderIndex).Should().Equal(1, 2, 3, 4, 5, 6);
        plan.Stages.Select(s => s.OrderIndex).Should().Equal(1, 2, 3, 4);
        plan.Rationale.Should().Contain("kiểm tra đầu vào");
    }

    [Fact]
    public void PreTest_is_dropped_silently_when_schedule_has_no_room()
    {
        var plan = LearningPathPlanner.Build(Input([Lesson("A"), Lesson("B")], 1, [1, 3, 5], preTest: true));

        plan.HasPreTest.Should().BeFalse();
        plan.Stages.Should().NotContain(s => s.Strategy == StageStrategies.PreTest);
        plan.Stages.SelectMany(s => s.Sessions).Should().HaveCount(3);
    }

    [Theory]
    [InlineData(StageStrategies.Remediate, CognitiveLevel.Recognize, 70)]
    [InlineData(StageStrategies.Consolidate, CognitiveLevel.Recognize, 80)]
    [InlineData(StageStrategies.Extend, CognitiveLevel.Understand, 85)]
    public void Remedial_session_reviews_then_goes_easier_then_rechecks(string strategy, CognitiveLevel quizLevel, int threshold)
    {
        var activities = LearningPathPlanner.BuildRemedialSession(Lesson("A"), strategy, 45);

        activities.Select(a => a.Kind).Should().Equal(
            LearningActivityKinds.Flashcard, LearningActivityKinds.Quiz, LearningActivityKinds.Checkpoint);
        activities.Sum(a => a.Minutes).Should().Be(45);
        activities[1].Level.Should().Be(quizLevel);
        activities[1].HintsAllowed.Should().BeGreaterThan(0);
        activities[2].PassThresholdPercent.Should().Be(threshold);
        activities[2].CanTestOut.Should().BeFalse();
    }

    // ── Adaptation helpers ──────────────────────────────────────────────────

    [Fact]
    public void MasteryByLesson_counts_each_item_once_by_lesson_and_level()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        GradedItem Item(Guid lesson, CognitiveLevel level, decimal earned) =>
            new(Guid.NewGuid(), Guid.NewGuid(), lesson, level, earned, earned >= 1m);

        var result = LearningPathAdaptation.MasteryByLesson(
        [
            Item(a, CognitiveLevel.Recognize, 1m), Item(a, CognitiveLevel.Recognize, 0m), Item(a, CognitiveLevel.Apply, 0.5m),
            Item(b, CognitiveLevel.Apply, 1m),
            new GradedItem(Guid.NewGuid(), null, null, CognitiveLevel.Apply, 1m, true)
        ]);

        result.Keys.Should().BeEquivalentTo([a, b]);
        result[a].Overall.Count.Should().Be(3);
        result[a].Overall.Percent.Should().Be(50m);
        result[a].Level(CognitiveLevel.Recognize).Percent.Should().Be(50m);
    }

    [Fact]
    public void Renumber_places_an_inserted_session_after_its_predecessor()
    {
        var path = new LearningPath();
        var stage1 = new LearningPathStage { OrderIndex = 1 };
        var stage2 = new LearningPathStage { OrderIndex = 2 };
        var s1 = Session(1, Monday, 2);
        var inserted = Session(1, Monday.AddDays(1), 2);
        var s2 = Session(2, Monday.AddDays(2), 1);
        stage1.Sessions.Add(s1);
        stage1.Sessions.Add(inserted);
        stage2.Sessions.Add(s2);
        path.Stages.Add(stage2);
        path.Stages.Add(stage1);
        s1.Activities.First().IsDeleted = true;

        LearningPathAdaptation.Renumber(path);

        new[] { s1.OrderIndex, inserted.OrderIndex, s2.OrderIndex }.Should().Equal(1, 2, 3);
        LearningProgressEngine.OrderedActivities(path).Select(a => a.OrderIndex).Should().Equal(1, 2, 3, 4);
        LearningProgressEngine.OrderedActivities(path).First().SessionId.Should().Be(s1.SessionId);
    }

    private static LearningPathSession Session(int order, DateOnly date, int activities)
    {
        var session = new LearningPathSession { OrderIndex = order, ScheduledDate = date };
        for (var i = 1; i <= activities; i++)
            session.Activities.Add(new LearningPathActivity { SessionId = session.SessionId, OrderIndex = i });
        return session;
    }

    [Fact]
    public void MissingByLevel_uses_planned_mix_and_never_exceeds_missing_total()
    {
        var checkpoint = new LearningPathActivity
        {
            Kind = LearningActivityKinds.Checkpoint, EstimatedMinutes = 14, RequestedItemCount = 7
        };
        var planned = LearningPathAdaptation.PlannedLevelCounts(checkpoint, StageStrategies.Remediate);
        planned.Values.Sum().Should().Be(7);

        var have = new QuizContent([Q(CognitiveLevel.Recognize), Q(CognitiveLevel.Recognize)]);
        var missing = LearningPathAdaptation.MissingByLevel(checkpoint, StageStrategies.Remediate, have);

        missing.Values.Sum().Should().Be(5);
        missing.Keys.Should().NotContain(CognitiveLevel.Apply);

        var quiz = new LearningPathActivity
        {
            Kind = LearningActivityKinds.Quiz, TargetLevel = CognitiveLevel.Apply, RequestedItemCount = 4
        };
        // Adjacent-level fill: 3 Understand questions sit in an Apply quiz; 1 is still missing.
        LearningPathAdaptation.MissingByLevel(quiz, StageStrategies.Extend,
                new QuizContent([Q(CognitiveLevel.Understand), Q(CognitiveLevel.Understand), Q(CognitiveLevel.Understand)]))
            .Should().BeEquivalentTo(new Dictionary<CognitiveLevel, int> { [CognitiveLevel.Apply] = 1 });
    }

    private static QuizQuestion Q(CognitiveLevel level) =>
        new(Guid.NewGuid(), Guid.NewGuid(), null, null, level, "MCQ", "?", [], []);

    // ── Leitner ─────────────────────────────────────────────────────────────

    [Fact]
    public void Leitner_moves_up_on_success_and_resets_on_lapse()
    {
        LearningFlashcardScheduler.Initial(remembered: true, Monday).Should().Be((2, Monday.AddDays(2)));
        LearningFlashcardScheduler.Initial(remembered: false, Monday).Should().Be((1, Monday.AddDays(1)));
        LearningFlashcardScheduler.Next(4, remembered: true, Monday).Should().Be((5, Monday.AddDays(14)));
        LearningFlashcardScheduler.Next(5, remembered: true, Monday).Should().Be((5, Monday.AddDays(14)));
        LearningFlashcardScheduler.Next(5, remembered: false, Monday).Should().Be((1, Monday.AddDays(1)));
    }

    // ── AI guardrails (Backend layer) ───────────────────────────────────────

    [Fact]
    public void SafeHints_drop_answer_quotes_duplicates_and_extra_hints()
    {
        var question = new QuizQuestion(Guid.NewGuid(), Guid.NewGuid(), null, null, CognitiveLevel.Recognize, "MCQ", "?",
            [new QuizOption(Guid.NewGuid(), "x = 2", true), new QuizOption(Guid.NewGuid(), "x = 3", false)], []);

        var hints = LearningPathService.SafeHints(
            ["Nhớ lại công thức", "Đáp án là  X = 2", "nhớ lại công thức", "Tính Δ trước", "Thừa"], question, 2, out var dropped);

        hints.Should().Equal("Nhớ lại công thức", "Tính Δ trước");
        dropped.Should().Be(2);
    }

    [Fact]
    public void ToQuizQuestion_rejects_unknown_node_bad_key_and_duplicate_choices()
    {
        var node = Guid.NewGuid();
        var lesson = Guid.NewGuid();
        var allowed = new HashSet<Guid> { node };
        var map = new Dictionary<Guid, Guid> { [node] = lesson };
        LearningPathAiGeneratedQuestion Gen(Guid knowledge, string[] correct, string secondChoice = "2") =>
            new(knowledge, "Tính 1 + 1", [new("A", "1"), new("b", secondChoice)], correct, "1 + 1 = 2");

        var ok = LearningPathService.ToQuizQuestion(Gen(node, ["B"]), CognitiveLevel.Recognize, allowed, map);
        ok.Should().NotBeNull();
        ok!.Options.Single(o => o.IsCorrect).Content.Should().Be("2");
        ok.LessonNodeId.Should().Be(lesson);
        ok.Source.Should().Be(LearningContentSources.Ai);

        LearningPathService.ToQuizQuestion(Gen(Guid.NewGuid(), ["B"]), CognitiveLevel.Recognize, allowed, map).Should().BeNull();
        LearningPathService.ToQuizQuestion(Gen(node, ["C"]), CognitiveLevel.Recognize, allowed, map).Should().BeNull();
        LearningPathService.ToQuizQuestion(Gen(node, []), CognitiveLevel.Recognize, allowed, map).Should().BeNull();
        LearningPathService.ToQuizQuestion(Gen(node, ["A"], secondChoice: " 1 "), CognitiveLevel.Recognize, allowed, map).Should().BeNull();
    }

    [Fact]
    public void Grader_handles_pre_test_like_a_quiz()
    {
        var right = new QuizOption(Guid.NewGuid(), "A", true);
        var q = new QuizQuestion(Guid.NewGuid(), Guid.NewGuid(), null, Guid.NewGuid(), CognitiveLevel.Apply, "MCQ", "?",
            [right, new QuizOption(Guid.NewGuid(), "B", false)], []);

        var result = LearningActivityGrader.Grade(
            LearningActivityKinds.PreTest,
            LearningContentJson.Serialize(new QuizContent([q])),
            new ActivitySubmission([new QuizAnswerSubmission(q.Id, [right.Id], null)], null, null));

        result.ScorePercent.Should().Be(100m);
        result.Items.Single().LessonNodeId.Should().Be(q.LessonNodeId);
    }
}
