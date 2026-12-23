using FluentAssertions;
using TuteClass.Application.Services.Classes.Models;
using TuteClass.Application.Services.Classes.Validators;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Classes;

public sealed class CreateClassInputValidatorTests
{
    private readonly CreateClassInputValidator _validator = new();

    [Theory]
    [InlineData("{\"tuitionCycleMonths\":2.5}")]
    [InlineData("{\"tuitionCycleSessions\":3.3}")]
    public void FractionalCycles_CannotDeserializeToIntegerContract(string json)
    {
        var options = new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        FluentActions.Invoking(() => System.Text.Json.JsonSerializer.Deserialize<ClassSettingsInput>(json, options))
            .Should().Throw<System.Text.Json.JsonException>();
    }

    [Theory]
    [InlineData(0, 8, false)]
    [InlineData(-1, 8, false)]
    [InlineData(1, 0, false)]
    [InlineData(1, -2, false)]
    [InlineData(5, 12, true)]
    public void TuitionCycles_RequirePositiveIntegers(int months, int sessions, bool valid)
    {
        var input = new CreateClassInput("Toán 9A", null, Guid.NewGuid(), ClassGradeLevels.Grade9,
            Settings: new ClassSettingsInput(TuitionCycleMonths: months, TuitionCycleSessions: sessions));
        _validator.Validate(input).IsValid.Should().Be(valid);
    }

    [Fact]
    public void Validate_ValidInput_ShouldNotHaveAnyErrors()
    {
        var input = new CreateClassInput(
            ClassName: "Toán 12A1",
            ImageUrl: "https://example.com/image.jpg",
            SubjectId: Guid.NewGuid(),
            GradeLevel: ClassGradeLevels.Grade12,
            Description: "Lớp luyện thi đại học",
            Settings: new ClassSettingsInput());

        var result = _validator.Validate(input);

        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void Validate_EmptyClassName_ShouldHaveValidationError(string? className)
    {
        var input = new CreateClassInput(
            ClassName: className!,
            ImageUrl: null,
            SubjectId: Guid.NewGuid(),
            GradeLevel: ClassGradeLevels.Grade12);

        var result = _validator.Validate(input);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(CreateClassInput.ClassName));
    }

    [Fact]
    public void Validate_WhitespaceClassName_ShouldHaveValidationError()
    {
        var input = new CreateClassInput(
            ClassName: "    ",
            ImageUrl: null,
            SubjectId: Guid.NewGuid(),
            GradeLevel: ClassGradeLevels.Grade12);

        var result = _validator.Validate(input);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(CreateClassInput.ClassName));
    }

    [Fact]
    public void Validate_ClassNameTooLong_ShouldHaveValidationError()
    {
        var longName = new string('A', 256);
        var input = new CreateClassInput(
            ClassName: longName,
            ImageUrl: null,
            SubjectId: Guid.NewGuid(),
            GradeLevel: ClassGradeLevels.Grade12);

        var result = _validator.Validate(input);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(CreateClassInput.ClassName));
    }

    [Fact]
    public void Validate_EmptySubjectId_ShouldHaveValidationError()
    {
        var input = new CreateClassInput(
            ClassName: "Vật lý 10",
            ImageUrl: null,
            SubjectId: Guid.Empty,
            GradeLevel: ClassGradeLevels.Grade10);

        var result = _validator.Validate(input);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(CreateClassInput.SubjectId));
    }

    [Theory]
    [InlineData("InvalidGrade")]
    [InlineData("Lớp 12")]
    [InlineData("Grade13")]
    [InlineData("10")]
    [InlineData("Grade1")]
    [InlineData("")]
    [InlineData(null)]
    public void Validate_InvalidGradeLevel_ShouldHaveValidationError(string? gradeLevel)
    {
        var input = new CreateClassInput(
            ClassName: "Hóa 11",
            ImageUrl: null,
            SubjectId: Guid.NewGuid(),
            GradeLevel: gradeLevel!);

        var result = _validator.Validate(input);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(CreateClassInput.GradeLevel));
    }

    [Theory]
    [InlineData(ClassGradeLevels.Grade6)]
    [InlineData(ClassGradeLevels.Grade7)]
    [InlineData(ClassGradeLevels.Grade8)]
    [InlineData(ClassGradeLevels.Grade9)]
    [InlineData(ClassGradeLevels.Grade10)]
    [InlineData(ClassGradeLevels.Grade11)]
    [InlineData(ClassGradeLevels.Grade12)]
    [InlineData(ClassGradeLevels.University)]
    [InlineData(ClassGradeLevels.College)]
    [InlineData(ClassGradeLevels.Other)]
    public void Validate_AllAllowedGradeLevels_ShouldBeValid(string gradeLevel)
    {
        var input = new CreateClassInput(
            ClassName: "Lớp học",
            ImageUrl: null,
            SubjectId: Guid.NewGuid(),
            GradeLevel: gradeLevel);

        var result = _validator.Validate(input);

        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(14)]
    [InlineData(241)]
    [InlineData(0)]
    public void Validate_SessionDurationOutOfRange_ShouldHaveValidationError(int duration)
    {
        var input = new CreateClassInput(
            ClassName: "Toán 12A1",
            ImageUrl: null,
            SubjectId: Guid.NewGuid(),
            GradeLevel: ClassGradeLevels.Grade12,
            Settings: new ClassSettingsInput(SessionDurationMinutes: duration));

        var result = _validator.Validate(input);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName.Contains("SessionDurationMinutes"));
    }

    [Fact]
    public void Validate_SessionDuration120_ShouldBeValid()
    {
        var input = new CreateClassInput(
            ClassName: "Toán 12A1",
            ImageUrl: null,
            SubjectId: Guid.NewGuid(),
            GradeLevel: ClassGradeLevels.Grade12,
            Settings: new ClassSettingsInput(SessionDurationMinutes: 120));

        var result = _validator.Validate(input);

        result.IsValid.Should().BeTrue();
    }
}
