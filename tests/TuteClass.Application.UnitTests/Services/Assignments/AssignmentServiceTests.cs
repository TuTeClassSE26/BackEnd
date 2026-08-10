using FluentAssertions;
using TuteClass.Application.Services.Assignments;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class AssignmentServiceTests
{
    [Fact]
    public void Skeleton_CanConstruct()
    {
        var sut = new AssignmentService();
        sut.Should().NotBeNull();
    }
}
