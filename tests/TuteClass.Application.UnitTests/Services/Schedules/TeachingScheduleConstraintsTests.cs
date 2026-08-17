using FluentAssertions;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Schedules;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Schedules;

public sealed class TeachingScheduleConstraintsTests
{
    [Fact]
    public void EnsureSessionTiming_90MinuteSlotInsideWindow_DoesNotThrow()
    {
        var startUtc = IctToUtc(2026, 8, 17, 18, 0);
        var endUtc = IctToUtc(2026, 8, 17, 19, 30);

        var act = () => TeachingScheduleConstraints.EnsureSessionTiming(
            startUtc,
            endUtc,
            TeachingScheduleDefaults.DefaultSessionDurationMinutes,
            TeachingScheduleDefaults.DefaultTeachingWindowStart,
            TeachingScheduleDefaults.DefaultTeachingWindowEnd);

        act.Should().NotThrow();
    }

    [Fact]
    public void EnsureSessionTiming_DurationMismatch_ThrowsBadRequest()
    {
        var startUtc = IctToUtc(2026, 8, 17, 18, 0);
        var endUtc = IctToUtc(2026, 8, 17, 20, 0);

        var act = () => TeachingScheduleConstraints.EnsureSessionTiming(
            startUtc,
            endUtc,
            90,
            TeachingScheduleDefaults.DefaultTeachingWindowStart,
            TeachingScheduleDefaults.DefaultTeachingWindowEnd);

        act.Should().Throw<BadRequestException>()
            .Where(ex => ex.Code == TeachingScheduleConstraints.DurationMismatchCode)
            .WithMessage("Session duration must be 90 minutes.");
    }

    [Fact]
    public void EnsureSessionTiming_EndsAfterWindow_ThrowsBadRequest()
    {
        var startUtc = IctToUtc(2026, 8, 17, 20, 0);
        var endUtc = IctToUtc(2026, 8, 17, 21, 30);

        var act = () => TeachingScheduleConstraints.EnsureSessionTiming(
            startUtc,
            endUtc,
            90,
            TeachingScheduleDefaults.DefaultTeachingWindowStart,
            TeachingScheduleDefaults.DefaultTeachingWindowEnd);

        act.Should().Throw<BadRequestException>()
            .Where(ex => ex.Code == TeachingScheduleConstraints.OutsideTeachingWindowCode);
    }

    [Fact]
    public void EnsureSessionTiming_StartsBeforeWindow_ThrowsBadRequest()
    {
        var startUtc = IctToUtc(2026, 8, 17, 6, 30);
        var endUtc = IctToUtc(2026, 8, 17, 8, 0);

        var act = () => TeachingScheduleConstraints.EnsureSessionTiming(
            startUtc,
            endUtc,
            90,
            TeachingScheduleDefaults.DefaultTeachingWindowStart,
            TeachingScheduleDefaults.DefaultTeachingWindowEnd);

        act.Should().Throw<BadRequestException>()
            .Where(ex => ex.Code == TeachingScheduleConstraints.OutsideTeachingWindowCode);
    }

    [Fact]
    public void EnsureSessionTiming_ExactlyAtWindowEdges_DoesNotThrow()
    {
        var startUtc = IctToUtc(2026, 8, 17, 19, 30);
        var endUtc = IctToUtc(2026, 8, 17, 21, 0);

        var act = () => TeachingScheduleConstraints.EnsureSessionTiming(
            startUtc,
            endUtc,
            90,
            TeachingScheduleDefaults.DefaultTeachingWindowStart,
            TeachingScheduleDefaults.DefaultTeachingWindowEnd);

        act.Should().NotThrow();
    }

    private static DateTime IctToUtc(int year, int month, int day, int hour, int minute)
    {
        var local = new DateTime(year, month, day, hour, minute, 0, DateTimeKind.Unspecified);
        return DateTime.SpecifyKind(local.AddHours(-7), DateTimeKind.Utc);
    }
}
