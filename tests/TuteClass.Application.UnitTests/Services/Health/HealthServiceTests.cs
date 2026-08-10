using FluentAssertions;
using TuteClass.Application.Services.Health;

namespace TuteClass.Application.UnitTests.Services.Health;

public sealed class HealthServiceTests
{
    [Fact]
    public async Task Ping_ReturnsRunningMessage()
    {
        var sut = new HealthService();

        var result = await sut.PingAsync();

        result.Message.Should().Be("TuteClass API is running.");
        result.TimestampUtc.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(5));
    }
}
