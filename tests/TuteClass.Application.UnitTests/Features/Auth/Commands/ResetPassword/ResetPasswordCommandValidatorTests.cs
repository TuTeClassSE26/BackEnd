using FluentAssertions;
using TuteClass.Application.Features.Auth.Commands.ResetPassword;

namespace TuteClass.Application.UnitTests.Features.Auth.Commands.ResetPassword;

public sealed class ResetPasswordCommandValidatorTests
{
    private readonly ResetPasswordCommandValidator _sut = new();

    [Fact]
    public void Validate_ValidCommand_ShouldPass()
    {
        var result = _sut.Validate(new ResetPasswordCommand("some_token", "NewPassword123"));

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validate_ShortPassword_ShouldFail()
    {
        var result = _sut.Validate(new ResetPasswordCommand("some_token", "short"));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(x => x.PropertyName == "NewPassword");
    }
}
