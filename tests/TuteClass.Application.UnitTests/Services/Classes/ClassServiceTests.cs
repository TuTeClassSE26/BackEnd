using FluentAssertions;
using TuteClass.Application.Services.Classes;

namespace TuteClass.Application.UnitTests.Services.Classes;

public sealed class ClassServiceTests
{
    [Fact]
    public void Skeleton_CanConstruct()
    {
        var sut = new ClassService();
        sut.Should().NotBeNull();
    }
}
