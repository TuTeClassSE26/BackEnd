using FluentAssertions;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments.Validators;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class ExamImportScoreRulesTests
{
    [Theory]
    [InlineData(3)]
    [InlineData(23)]
    [InlineData(100)]
    public void NormalizeScoresToTen_QuestionCounts_AlwaysSumToTenWithTenthIncrements(int count)
    {
        var items = Enumerable.Range(1, count)
            .Select(i => (Guid.NewGuid(), i, (decimal)i))
            .ToList();

        var scores = ExamImportScoreRules.NormalizeScoresToTen(items);

        scores.Should().HaveCount(count);
        scores.Sum().Should().Be(10.0m);
        scores.Should().OnlyContain(score => ExamImportScoreRules.IsValidScoreIncrement(score));
    }

    [Fact]
    public void NormalizeScoresToTen_AllNonPositive_SplitsEvenlyPreferringLowerOrderIndex()
    {
        var q1 = Guid.NewGuid();
        var q2 = Guid.NewGuid();
        var q3 = Guid.NewGuid();

        var scores = ExamImportScoreRules.NormalizeScoresToTen(
        [
            (q1, 1, 0m),
            (q2, 2, -1m),
            (q3, 3, 0m)
        ]);

        scores.Should().Equal(3.4m, 3.3m, 3.3m);
        scores.Sum().Should().Be(10.0m);
    }

    [Fact]
    public void NormalizeScoresToTen_LargestRemainder_IsStableByOrderIndex()
    {
        var scores = ExamImportScoreRules.NormalizeScoresToTen(
        [
            (Guid.NewGuid(), 1, 1m),
            (Guid.NewGuid(), 2, 1m),
            (Guid.NewGuid(), 3, 1m)
        ]);

        scores.Should().Equal(3.4m, 3.3m, 3.3m);
    }

    [Fact]
    public void NormalizeScoresToTen_OverCapacity_ThrowsExpectedCode()
    {
        var items = Enumerable.Range(1, 101)
            .Select(i => (Guid.NewGuid(), i, 1m))
            .ToList();

        var act = () => ExamImportScoreRules.NormalizeScoresToTen(items);

        act.Should().Throw<BadRequestException>()
            .Which.Code.Should().Be("QUESTION_COUNT_EXCEEDS_SCORE_CAPACITY");
    }
}
