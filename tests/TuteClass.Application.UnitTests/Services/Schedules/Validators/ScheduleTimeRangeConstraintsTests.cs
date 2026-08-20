using FluentAssertions;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Schedules.Validators;

namespace TuteClass.Application.UnitTests.Services.Schedules.Validators;

public sealed class ScheduleTimeRangeConstraintsTests
{
    [Fact]
    public void EnsureValidTimeRange_EndAfterStart_DoesNotThrow()
    {
        var startUtc = new DateTime(2026, 8, 17, 11, 0, 0, DateTimeKind.Utc);
        var endUtc = new DateTime(2026, 8, 17, 13, 0, 0, DateTimeKind.Utc);

        var act = () => ScheduleTimeRangeConstraints.EnsureValidTimeRange(startUtc, endUtc);

        act.Should().NotThrow();
    }

    [Fact]
    public void EnsureValidTimeRange_EndEqualsStart_ThrowsBadRequest()
    {
        var startUtc = new DateTime(2026, 8, 17, 11, 0, 0, DateTimeKind.Utc);

        var act = () => ScheduleTimeRangeConstraints.EnsureValidTimeRange(startUtc, startUtc);

        act.Should().Throw<BadRequestException>()
            .Where(ex => ex.Code == ScheduleTimeRangeConstraints.InvalidTimeRangeCode);
    }

    [Fact]
    public void EnsureValidTimeRange_EndBeforeStart_ThrowsBadRequest()
    {
        var startUtc = new DateTime(2026, 8, 17, 11, 0, 0, DateTimeKind.Utc);
        var endUtc = new DateTime(2026, 8, 17, 10, 0, 0, DateTimeKind.Utc);

        var act = () => ScheduleTimeRangeConstraints.EnsureValidTimeRange(startUtc, endUtc);

        act.Should().Throw<BadRequestException>()
            .Where(ex => ex.Code == ScheduleTimeRangeConstraints.InvalidTimeRangeCode);
    }
}
