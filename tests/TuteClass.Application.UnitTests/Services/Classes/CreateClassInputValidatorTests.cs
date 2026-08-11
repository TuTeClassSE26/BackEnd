using FluentAssertions;
using TuteClass.Application.Services.Classes.Models;
using TuteClass.Application.Services.Classes.Validators;
using TuteClass.Domain.Entities.Classes;

namespace TuteClass.Application.UnitTests.Services.Classes;

public sealed class CreateClassInputValidatorTests
{
    private readonly CreateClassInputValidator _validator = new();

    [Fact]
    public void Validate_ValidInput_ShouldNotHaveAnyErrors()
    {
        var input = new CreateClassInput(
            ClassName: "Toán 12A1",
            ImageUrl: "https://example.com/image.jpg",
            SubjectId: Guid.NewGuid(),
            GradeLevel: GradeLevels.Grade12,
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
            GradeLevel: GradeLevels.Grade12);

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
            GradeLevel: GradeLevels.Grade12);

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
            GradeLevel: GradeLevels.Grade12);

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
            GradeLevel: GradeLevels.Grade10);

        var result = _validator.Validate(input);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(CreateClassInput.SubjectId));
    }

    [Theory]
    [InlineData("InvalidGrade")]
    [InlineData("Lớp 12")]
    [InlineData("Grade13")]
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
    [InlineData(GradeLevels.Grade6)]
    [InlineData(GradeLevels.Grade7)]
    [InlineData(GradeLevels.Grade8)]
    [InlineData(GradeLevels.Grade9)]
    [InlineData(GradeLevels.Grade10)]
    [InlineData(GradeLevels.Grade11)]
    [InlineData(GradeLevels.Grade12)]
    [InlineData(GradeLevels.University)]
    [InlineData(GradeLevels.College)]
    [InlineData(GradeLevels.Other)]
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
}
