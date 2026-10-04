using FluentAssertions;
using TuteClass.Application.Services.Schedules;

namespace TuteClass.Application.UnitTests.Services.Schedules;

public sealed class AbsencePolicyTests
{
    [Theory]
    [InlineData(0, 20, null)]
    [InlineData(1, 20, null)]
    [InlineData(2, 20, 10)]
    [InlineData(3, 20, 15)]
    [InlineData(4, 20, 20)]
    [InlineData(5, 20, 25)]
    [InlineData(8, 20, 25)]
    [InlineData(1, 0, null)]
    public void HighestReachedMilestone_UsesTotalSessions(int absent, int total, int? expected)
        => AbsencePolicy.HighestReachedMilestone(absent, total).Should().Be(expected);

    [Fact]
    public void HighestReachedMilestone_SkipsToHighestWhenJumping()
        => AbsencePolicy.HighestReachedMilestone(1, 4).Should().Be(25);

    [Theory]
    [InlineData(5, 20, false)]
    [InlineData(6, 20, true)]
    [InlineData(1, 0, false)]
    public void ExceedsTeacherThreshold_IsStrictlyAbove25Percent(int absent, int total, bool expected)
        => AbsencePolicy.ExceedsTeacherThreshold(absent, total).Should().Be(expected);
}
