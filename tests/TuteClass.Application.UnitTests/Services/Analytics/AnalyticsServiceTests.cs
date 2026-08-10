using FluentAssertions;
using TuteClass.Application.Services.Analytics;

namespace TuteClass.Application.UnitTests.Services.Analytics;

public sealed class AnalyticsServiceTests
{
    [Fact]
    public void Skeleton_CanConstruct()
    {
        var sut = new AnalyticsService();
        sut.Should().NotBeNull();
    }
}
