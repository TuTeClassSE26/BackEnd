using FluentAssertions;
using TuteClass.Application.Services.LearningPaths.Content;
using TuteClass.Domain.Enums;
using Xunit;

namespace TuteClass.Application.UnitTests.Services.LearningPaths;

public sealed class LearningPathCheckerTests
{
    private static readonly Guid Right = Guid.NewGuid();
    private static readonly Guid Wrong = Guid.NewGuid();
    private static readonly QuizQuestion Mcq = new(
        Guid.NewGuid(), Guid.NewGuid(), null, null, CognitiveLevel.Recognize, "MCQ", "1 + 1 = ?",
        [new QuizOption(Right, "2", true), new QuizOption(Wrong, "3", false)], [], null, "Vì 1 + 1 = 2");
    private static readonly QuizQuestion Other = Mcq with { Id = Guid.NewGuid() };

    [Fact]
    public void Quiz_returns_only_answered_items_with_their_key()
    {
        var json = LearningContentJson.Serialize(new QuizContent([Mcq, Other]));
        var result = LearningActivityChecker.Check(
            LearningActivityKinds.Quiz, json,
            new ActivitySubmission([new QuizAnswerSubmission(Mcq.Id, [Wrong], null)], null, null));

        result.Should().ContainSingle();
        result[0].ItemId.Should().Be(Mcq.Id);
        result[0].Correct.Should().BeFalse();
        result[0].CorrectOptionIds.Should().Equal(Right);
        result[0].Explanation.Should().Be("Vì 1 + 1 = 2");
    }

    [Fact]
    public void Matching_reveals_the_right_side_of_checked_pairs_only()
    {
        var pairA = new MatchingPair(Guid.NewGuid(), Guid.NewGuid(), null, "A", "a");
        var pairB = new MatchingPair(Guid.NewGuid(), Guid.NewGuid(), null, "B", "b");
        var json = LearningContentJson.Serialize(new MatchingContent([pairA, pairB]));

        var result = LearningActivityChecker.Check(
            LearningActivityKinds.Matching, json,
            new ActivitySubmission(null, [new MatchSubmission(pairA.LeftId, pairA.RightId)], null));

        result.Should().ContainSingle(r => r.ItemId == pairA.LeftId && r.Correct && r.CorrectRightId == pairA.RightId);
    }

    [Theory]
    [InlineData(LearningActivityKinds.Checkpoint)]
    [InlineData(LearningActivityKinds.PreTest)]
    [InlineData(LearningActivityKinds.FinalTest)]
    [InlineData(LearningActivityKinds.Flashcard)]
    public void Tests_and_flashcards_cannot_be_checked(string kind)
    {
        LearningActivityChecker.IsCheckable(kind).Should().BeFalse();
        var act = () => LearningActivityChecker.Check(kind, "{}", new ActivitySubmission(null, null, null));
        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
