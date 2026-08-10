using FluentAssertions;
using TuteClass.Application.Features.Auth.Commands.Logout;

namespace TuteClass.Application.UnitTests.Features.Auth.Commands.Logout;

public sealed class LogoutCommandValidatorTests
{
    private readonly LogoutCommandValidator _sut = new();

    [Fact]
    public void Validate_NonEmptyToken_ShouldPass()
    {
        _sut.Validate(new LogoutCommand("token")).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validate_EmptyToken_ShouldFail()
    {
        var result = _sut.Validate(new LogoutCommand(""));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(x => x.PropertyName == "RefreshToken");
    }
}
