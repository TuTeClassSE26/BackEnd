using FluentAssertions;
using TuteClass.Application.Services.Users.Models;
using TuteClass.Application.Services.Users.Validators;

namespace TuteClass.Application.UnitTests.Services.Users;

public sealed class UpdateTeacherTeachingWindowValidatorTests
{
    private readonly UpdateTeacherTeachingWindowValidator _validator = new();

    [Fact]
    public void Validate_DefaultWindow_IsValid()
    {
        var result = _validator.Validate(new UpdateTeacherTeachingWindowInput("07:00", "21:00"));

        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("7:00")]
    [InlineData("25:00")]
    [InlineData("")]
    public void Validate_InvalidStart_IsInvalid(string start)
    {
        var result = _validator.Validate(new UpdateTeacherTeachingWindowInput(start, "21:00"));

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validate_StartNotBeforeEnd_IsInvalid()
    {
        var result = _validator.Validate(new UpdateTeacherTeachingWindowInput("21:00", "07:00"));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.ErrorMessage.Contains("start must be before end"));
    }
}
