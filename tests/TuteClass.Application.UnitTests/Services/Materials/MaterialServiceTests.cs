using FluentAssertions;
using TuteClass.Application.Services.Materials;

namespace TuteClass.Application.UnitTests.Services.Materials;

public sealed class MaterialServiceTests
{
    [Fact]
    public void Skeleton_CanConstruct()
    {
        var sut = new MaterialService();
        sut.Should().NotBeNull();
    }
}
