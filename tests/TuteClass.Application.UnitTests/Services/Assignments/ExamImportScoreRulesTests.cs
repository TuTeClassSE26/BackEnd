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

    // Found on tuteclass.site: "mỗi câu 2 điểm" + "Tự luận 6 điểm" came out as 2.1 / 2.0 / 5.9.
    [Fact]
    public void NormalizeScoresToTen_ScoresAlreadySummingToTen_AreKept()
    {
        var scores = ExamImportScoreRules.NormalizeScoresToTen(
        [
            (Guid.NewGuid(), 1, 2m),
            (Guid.NewGuid(), 2, 2m),
            (Guid.NewGuid(), 3, 6m)
        ]);

        scores.Should().Equal(2.0m, 2.0m, 6.0m);
    }

    [Fact]
    public void NormalizeScoresToTen_ScalesProportionsToTen()
    {
        var scores = ExamImportScoreRules.NormalizeScoresToTen(
        [
            (Guid.NewGuid(), 1, 1m),
            (Guid.NewGuid(), 2, 1m),
            (Guid.NewGuid(), 3, 3m),
            (Guid.NewGuid(), 4, 15m)
        ]);

        scores.Should().Equal(0.5m, 0.5m, 1.5m, 7.5m);
    }

    [Fact]
    public void NormalizeScoresToTen_TinyWeight_StillGetsTheMinimum()
    {
        var scores = ExamImportScoreRules.NormalizeScoresToTen(
        [
            (Guid.NewGuid(), 1, 0.001m),
            (Guid.NewGuid(), 2, 5m),
            (Guid.NewGuid(), 3, 5m)
        ]);

        scores.Should().Equal(0.1m, 5.0m, 4.9m);
        scores.Sum().Should().Be(10.0m);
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
