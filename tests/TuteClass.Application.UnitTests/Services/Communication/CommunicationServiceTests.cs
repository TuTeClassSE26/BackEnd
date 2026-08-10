using FluentAssertions;
using TuteClass.Application.Services.Communication;

namespace TuteClass.Application.UnitTests.Services.Communication;

public sealed class CommunicationServiceTests
{
    [Fact]
    public void Skeleton_CanConstruct()
    {
        var sut = new CommunicationService();
        sut.Should().NotBeNull();
    }
}
