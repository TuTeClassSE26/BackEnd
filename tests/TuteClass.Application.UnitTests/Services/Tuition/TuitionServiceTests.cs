using FluentAssertions;
using TuteClass.Application.Services.Tuition;

namespace TuteClass.Application.UnitTests.Services.Tuition;

public sealed class TuitionServiceTests
{
    [Fact]
    public void Skeleton_CanConstruct()
    {
        var sut = new TuitionService();
        sut.Should().NotBeNull();
    }
}
