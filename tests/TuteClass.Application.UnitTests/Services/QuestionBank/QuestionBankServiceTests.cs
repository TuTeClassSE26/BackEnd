using FluentAssertions;
using TuteClass.Application.Services.QuestionBank;

namespace TuteClass.Application.UnitTests.Services.QuestionBank;

public sealed class QuestionBankServiceTests
{
    [Fact]
    public void Skeleton_CanConstruct()
    {
        var sut = new QuestionBankService();
        sut.Should().NotBeNull();
    }
}
