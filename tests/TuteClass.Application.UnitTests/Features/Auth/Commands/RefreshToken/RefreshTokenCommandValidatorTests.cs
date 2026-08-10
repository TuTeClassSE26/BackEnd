using FluentAssertions;
using TuteClass.Application.Features.Auth.Commands.RefreshToken;

namespace TuteClass.Application.UnitTests.Features.Auth.Commands.RefreshToken;

public sealed class RefreshTokenCommandValidatorTests
{
    private readonly RefreshTokenCommandValidator _sut = new();

    [Fact]
    public void Validate_NonEmptyToken_ShouldPass()
    {
        _sut.Validate(new RefreshTokenCommand("token")).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validate_EmptyToken_ShouldFail()
    {
        var result = _sut.Validate(new RefreshTokenCommand(""));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(x => x.PropertyName == "RefreshToken");
    }
}
