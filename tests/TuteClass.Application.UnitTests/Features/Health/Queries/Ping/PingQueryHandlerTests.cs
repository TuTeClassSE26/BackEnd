using FluentAssertions;
using TuteClass.Application.Features.Health.Queries.Ping;

namespace TuteClass.Application.UnitTests.Features.Health.Queries.Ping;

public sealed class PingQueryHandlerTests
{
    [Fact]
    public async Task Handle_ReturnsRunningMessage()
    {
        var handler = new PingQueryHandler();

        var result = await handler.Handle(new PingQuery(), CancellationToken.None);

        result.Message.Should().Contain("running");
        result.TimestampUtc.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(5));
    }
}
