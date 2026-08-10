using FluentAssertions;
using TuteClass.Application.Services.Subjects;

namespace TuteClass.Application.UnitTests.Services.Subjects;

public sealed class SubjectServiceTests
{
    [Fact]
    public void Skeleton_CanConstruct()
    {
        var sut = new SubjectService();
        sut.Should().NotBeNull();
    }
}
