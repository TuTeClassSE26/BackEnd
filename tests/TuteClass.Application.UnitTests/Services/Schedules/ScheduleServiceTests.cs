using FluentAssertions;
using TuteClass.Application.Services.Schedules;

namespace TuteClass.Application.UnitTests.Services.Schedules;

public sealed class ScheduleServiceTests
{
    [Fact]
    public void Skeleton_CanConstruct()
    {
        var sut = new ScheduleService();
        sut.Should().NotBeNull();
    }
}
