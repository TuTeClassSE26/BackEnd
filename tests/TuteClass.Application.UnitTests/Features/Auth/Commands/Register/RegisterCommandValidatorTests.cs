using FluentAssertions;
using TuteClass.Application.Features.Auth.Commands.Register;

namespace TuteClass.Application.UnitTests.Features.Auth.Commands.Register;

public sealed class RegisterCommandValidatorTests
{
    private readonly RegisterCommandValidator _sut = new();

    [Fact]
    public void Validate_ValidCommand_ShouldPass()
    {
        var command = new RegisterCommand("Valid Name", "valid@test.com", "StrongPass123", "Teacher");

        var result = _sut.Validate(command);

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validate_InvalidCommand_ShouldFailAllInvalidFields()
    {
        var command = new RegisterCommand("", "invalid-email", "short", "Admin");

        var result = _sut.Validate(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(x => x.PropertyName == "FullName");
        result.Errors.Should().Contain(x => x.PropertyName == "Email");
        result.Errors.Should().Contain(x => x.PropertyName == "Password");
        result.Errors.Should().Contain(x => x.PropertyName == "Role");
    }

    [Fact]
    public void Validate_AdminRole_ShouldRejectPublicRegistration()
    {
        var command = new RegisterCommand("Admin User", "admin@test.com", "StrongPass123", "Admin");

        var result = _sut.Validate(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().ContainSingle(x =>
            x.PropertyName == "Role" && x.ErrorMessage.Contains("Admin", StringComparison.Ordinal));
    }
}
