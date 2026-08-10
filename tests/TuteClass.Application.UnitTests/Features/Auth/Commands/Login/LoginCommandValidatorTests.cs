using FluentAssertions;
using TuteClass.Application.Features.Auth.Commands.Login;

namespace TuteClass.Application.UnitTests.Features.Auth.Commands.Login;

public sealed class LoginCommandValidatorTests
{
    private readonly LoginCommandValidator _sut = new();

    [Fact]
    public void Validate_ValidCommand_ShouldPass()
    {
        var result = _sut.Validate(new LoginCommand("test@tuteclass.com", "Password123"));

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validate_EmptyPasswordAndInvalidEmail_ShouldFail()
    {
        var result = _sut.Validate(new LoginCommand("invalid", ""));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(x => x.PropertyName == "Email");
        result.Errors.Should().Contain(x => x.PropertyName == "Password");
    }
}
