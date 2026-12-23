using FluentAssertions;
using TuteClass.Application.Services.LearningPaths.Content;
using TuteClass.Application.Services.LearningPaths.Planning;
using TuteClass.Domain.Entities.LearningPaths;
using TuteClass.Domain.Enums;
using Xunit;

namespace TuteClass.Application.UnitTests.Services.LearningPaths;

public sealed class LearningPathContentTests
{
    private static readonly PlannerLesson Lesson = new(
        Guid.NewGuid(), "Phương trình bậc hai", "Chương 2",
        [
            new PlannerKnowledge(Guid.NewGuid(), "Công thức nghiệm", "Giải được phương trình bằng công thức nghiệm"),
            new PlannerKnowledge(Guid.NewGuid(), "Định lí Vi-ét", "Tính tổng và tích hai nghiệm"),
            new PlannerKnowledge(Guid.NewGuid(), "Nhẩm nghiệm", null)
        ]);

    private static BankQuestionCandidate Candidate(PlannerKnowledge k, CognitiveLevel level, bool seen = false)
    {
        var right = new QuizOption(Guid.NewGuid(), "Đúng", true);
        return new BankQuestionCandidate(
            Guid.NewGuid(), k.NodeId, level, "MCQ", $"Câu {level}",
            [right, new QuizOption(Guid.NewGuid(), "Sai", false)], seen);
    }

    private static Dictionary<Guid, Guid> LessonMap() =>
        Lesson.Knowledge.ToDictionary(k => k.NodeId, _ => Lesson.LessonNodeId);

    [Theory]
    [InlineData(0, new int[0])]
    [InlineData(2, new[] { 2 })]
    [InlineData(6, new[] { 6 })]
    [InlineData(7, new[] { 3, 4 })]
    [InlineData(11, new[] { 5, 6 })]
    [InlineData(12, new[] { 6, 6 })]
    [InlineData(13, new[] { 4, 4, 5 })]
    public void Matching_rounds_hold_at_most_six_pairs_and_stay_balanced(int count, int[] sizes)
    {
        var rounds = LearningContentBuilder.MatchingRounds(count);
        rounds.Should().HaveCount(count).And.BeInAscendingOrder();
        rounds.GroupBy(r => r).Select(g => g.Count()).Should().Equal(sizes);
    }

    [Fact]
    public void Flashcards_and_matching_come_from_curriculum()
    {
        LearningContentBuilder.BuildFlashcards(Lesson, 10).Cards.Should().HaveCount(3);
        var matching = LearningContentBuilder.BuildMatching(Lesson, 6);
        matching.Pairs.Should().HaveCount(2, "the knowledge node without requirement cannot be matched");
        matching.Pairs.Should().OnlyContain(p => p.LeftId != p.RightId);
    }

    private static KnowledgeCardCandidate CardOn(PlannerKnowledge k, string term, string definition, string? match = null, string? keyword = null) =>
        new(Guid.NewGuid(), k.NodeId, term, definition, match, keyword, null, null, null);

    [Fact]
    public void Cards_come_first_spread_over_knowledge_and_curriculum_fills_the_rest()
    {
        var k = Lesson.Knowledge;
        var cards = new[]
        {
            CardOn(k[0], "Δ", "Δ = b² − 4ac", keyword: "B² − 4AC"),
            CardOn(k[0], "Nghiệm", "x = (−b ± √Δ) / 2a"),
            CardOn(k[1], "Tổng hai nghiệm", "x₁ + x₂ = −b/a", match: "−b/a")
        };

        var deck = LearningContentBuilder.BuildFlashcards(Lesson, 3, cards);
        deck.Cards.Select(c => c.Front).Should().Equal("Δ", "Tổng hai nghiệm", "Nghiệm");
        deck.Cards[0].Keyword.Should().Be("b² − 4ac", "the keyword keeps the casing of the definition");
        LearningContentBuilder.UsesCards(deck).Should().BeTrue();

        // Bigger deck: knowledge without a card ("Nhẩm nghiệm") gets its curriculum card.
        var big = LearningContentBuilder.BuildFlashcards(Lesson, 10, cards);
        big.Cards.Should().HaveCount(4);
        big.Cards.Last().Front.Should().Be("Nhẩm nghiệm");
        big.Cards.Last().SourceCardId.Should().BeNull();

        var matching = LearningContentBuilder.BuildMatching(Lesson, 6, cards);
        matching.Pairs.Select(p => (p.Left, p.Right)).Should().Equal(
            ("Δ", "Δ = b² − 4ac"), ("Tổng hai nghiệm", "−b/a"), ("Nghiệm", "x = (−b ± √Δ) / 2a"));
        LearningContentBuilder.UsesCards(matching).Should().BeTrue();

        LearningContentBuilder.UsesCards(LearningContentBuilder.BuildFlashcards(Lesson, 3)).Should().BeFalse();
    }

    [Fact]
    public void Matching_skips_duplicate_right_texts_and_keyword_must_be_inside_the_definition()
    {
        var k = Lesson.Knowledge;
        var cards = new[] { CardOn(k[0], "A", "same", match: "Cùng"), CardOn(k[1], "B", "same", match: "cùng") };
        LearningContentBuilder.BuildMatching(Lesson, 6, cards).Pairs.Select(p => p.Right)
            .Should().OnlyHaveUniqueItems().And.HaveCount(2, "the second card is skipped, the curriculum pair of node 2 fills in");

        LearningContentBuilder.KeywordOf("Δ = b² − 4ac", "4ac").Should().Be("4ac");
        LearningContentBuilder.KeywordOf("Δ = b² − 4ac", "xyz").Should().BeNull();
        LearningContentBuilder.KeywordOf("abc", "abc").Should().BeNull("nothing would be left around the blank");
        LearningContentBuilder.KeywordOf("abc", "  ").Should().BeNull();
    }

    [Fact]
    public void Picker_prefers_exact_unseen_then_falls_back_and_counts_missing()
    {
        var k = Lesson.Knowledge;
        var unseen = Candidate(k[0], CognitiveLevel.Apply);
        var seen = Candidate(k[1], CognitiveLevel.Apply, seen: true);
        var adjacent = Candidate(k[2], CognitiveLevel.Understand);
        var used = new HashSet<Guid>();

        var (questions, missing) = LearningContentBuilder.PickQuestions(
            [seen, adjacent, unseen], Lesson, LessonMap(),
            new Dictionary<CognitiveLevel, int> { [CognitiveLevel.Apply] = 4 }, used, "seed");

        questions.Select(q => q.SourceQuestionId).Should().Equal(unseen.QuestionId, seen.QuestionId, adjacent.QuestionId);
        missing.Should().Be(1);
        questions.Should().OnlyContain(q => q.LessonNodeId == Lesson.LessonNodeId);
        used.Should().HaveCount(3);
    }

    [Fact]
    public void Picker_never_reuses_a_question_inside_a_path_unless_allowed()
    {
        var only = Candidate(Lesson.Knowledge[0], CognitiveLevel.Recognize);
        var used = new HashSet<Guid>();
        var counts = new Dictionary<CognitiveLevel, int> { [CognitiveLevel.Recognize] = 1 };

        LearningContentBuilder.PickQuestions([only], Lesson, LessonMap(), counts, used, "s").Missing.Should().Be(0);
        LearningContentBuilder.PickQuestions([only], Lesson, LessonMap(), counts, used, "s").Missing.Should().Be(1);
        LearningContentBuilder.PickQuestions([only], Lesson, LessonMap(), counts, used, "s", allowReuse: true).Missing.Should().Be(0);
    }

    [Fact]
    public void Grader_scores_mcq_true_false_and_matching()
    {
        var mcqRight = new QuizOption(Guid.NewGuid(), "A", true);
        var mcq = new QuizQuestion(Guid.NewGuid(), Guid.NewGuid(), null, null, CognitiveLevel.Recognize, "MCQ", "?",
            [mcqRight, new QuizOption(Guid.NewGuid(), "B", false)], []);
        var s1 = new QuizOption(Guid.NewGuid(), "a", true);
        var s2 = new QuizOption(Guid.NewGuid(), "b", false);
        var tf = new QuizQuestion(Guid.NewGuid(), Guid.NewGuid(), null, null, CognitiveLevel.Understand, "TRUE_FALSE", "?",
            [s1, s2], []);
        var quizJson = LearningContentJson.Serialize(new QuizContent([mcq, tf]));

        var quiz = LearningActivityGrader.Grade(LearningActivityKinds.Quiz, quizJson, new ActivitySubmission(
            [
                new QuizAnswerSubmission(mcq.Id, [mcqRight.Id], null),
                new QuizAnswerSubmission(tf.Id, null, new Dictionary<Guid, bool> { [s1.Id] = true, [s2.Id] = true })
            ], null, null));

        quiz.ScorePercent.Should().Be(75m);

        var pairs = LearningContentBuilder.BuildMatching(Lesson, 6);
        var matching = LearningActivityGrader.Grade(
            LearningActivityKinds.Matching,
            LearningContentJson.Serialize(pairs),
            new ActivitySubmission(null, [new MatchSubmission(pairs.Pairs[0].LeftId, pairs.Pairs[0].RightId)], null));
        matching.ScorePercent.Should().Be(50m);
    }

    private static (LearningPath Path, LearningPathActivity[] Activities) PathWith(params LearningPathActivity[] activities)
    {
        var session = new LearningPathSession();
        foreach (var a in activities)
        {
            a.SessionId = session.SessionId;
            session.Activities.Add(a);
        }

        var stage = new LearningPathStage();
        stage.Sessions.Add(session);
        var path = new LearningPath { Status = LearningPathStatuses.Published };
        path.Stages.Add(stage);
        LearningProgressEngine.Refresh(path, DateTime.UtcNow);
        return (path, activities);
    }

    [Fact]
    public void Progress_unlocks_in_order_and_gates_on_threshold_until_attempts_run_out()
    {
        var (path, a) = PathWith(
            new LearningPathActivity { OrderIndex = 1, Kind = LearningActivityKinds.Checkpoint, PassThresholdPercent = 80m, MaxAttempts = 2 },
            new LearningPathActivity { OrderIndex = 2, Kind = LearningActivityKinds.Quiz });

        a[0].Status.Should().Be(LearningActivityStatuses.Available);
        a[1].Status.Should().Be(LearningActivityStatuses.Locked);

        LearningProgressEngine.RecordAttempt(path, a[0], 50m, "{}", DateTime.UtcNow);
        a[0].Status.Should().Be(LearningActivityStatuses.Available);
        a[1].Status.Should().Be(LearningActivityStatuses.Locked);

        LearningProgressEngine.RecordAttempt(path, a[0], 60m, "{}", DateTime.UtcNow);
        a[0].Status.Should().Be(LearningActivityStatuses.Completed);
        a[0].Passed.Should().BeFalse();
        a[1].Status.Should().Be(LearningActivityStatuses.Available);

        LearningProgressEngine.RecordAttempt(path, a[1], 10m, "{}", DateTime.UtcNow);
        path.Status.Should().Be(LearningPathStatuses.Completed);
    }

    [Fact]
    public void Passing_a_test_out_checkpoint_skips_the_rest_of_the_stage()
    {
        var (path, a) = PathWith(
            new LearningPathActivity { OrderIndex = 1, Kind = LearningActivityKinds.Checkpoint, PassThresholdPercent = 85m, MaxAttempts = 2, CanTestOut = true },
            new LearningPathActivity { OrderIndex = 2, Kind = LearningActivityKinds.Quiz },
            new LearningPathActivity { OrderIndex = 3, Kind = LearningActivityKinds.Checkpoint, PassThresholdPercent = 85m });

        LearningProgressEngine.RecordAttempt(path, a[0], 90m, "{}", DateTime.UtcNow);

        a[1].Status.Should().Be(LearningActivityStatuses.Skipped);
        a[2].Status.Should().Be(LearningActivityStatuses.Skipped);
        path.Status.Should().Be(LearningPathStatuses.Completed);
    }

    [Fact]
    public void Passing_a_test_out_checkpoint_keeps_the_challenge_sets_and_opens_the_first_one()
    {
        var (path, a) = PathWith(
            new LearningPathActivity { OrderIndex = 1, Kind = LearningActivityKinds.Checkpoint, PassThresholdPercent = 85m, MaxAttempts = 2, CanTestOut = true },
            new LearningPathActivity { OrderIndex = 2, Kind = LearningActivityKinds.Quiz },
            new LearningPathActivity { OrderIndex = 3, Kind = LearningActivityKinds.Quiz, IsChallenge = true },
            new LearningPathActivity { OrderIndex = 4, Kind = LearningActivityKinds.Checkpoint, PassThresholdPercent = 85m });

        LearningProgressEngine.RecordAttempt(path, a[0], 90m, "{}", DateTime.UtcNow);

        a[1].Status.Should().Be(LearningActivityStatuses.Skipped);
        a[2].Status.Should().Be(LearningActivityStatuses.Available, "the challenge is what the strong student moves on to");
        a[3].Status.Should().Be(LearningActivityStatuses.Skipped);
        path.Status.Should().NotBe(LearningPathStatuses.Completed);

        LearningProgressEngine.RecordAttempt(path, a[2], 40m, "{}", DateTime.UtcNow);
        a[2].Status.Should().Be(LearningActivityStatuses.Completed, "a challenge is not gated");
        path.Status.Should().Be(LearningPathStatuses.Completed);
    }
}
