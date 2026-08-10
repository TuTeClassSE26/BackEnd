using FluentAssertions;
using TuteClass.Application.Services.Ai;

namespace TuteClass.Application.UnitTests.Services.Ai;

public sealed class AiOrchestrationServiceTests
{
    [Fact]
    public void Skeleton_CanConstruct()
    {
        var sut = new AiOrchestrationService();
        sut.Should().NotBeNull();
    }
}
