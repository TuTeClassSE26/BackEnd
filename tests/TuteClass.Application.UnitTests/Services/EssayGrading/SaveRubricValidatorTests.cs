using FluentAssertions;
using TuteClass.Application.Services.EssayGrading.Models;
using TuteClass.Application.Services.EssayGrading.Validators;
using Xunit;

namespace TuteClass.Application.UnitTests.Services.EssayGrading;

public sealed class SaveRubricValidatorTests
{
    private static SaveRubricInput Input(string? source = null, Guid? assignmentId = null) =>
        new(null, assignmentId ?? Guid.NewGuid(), null, false, null, [new(1, "Step", 10m)], FinalAnswerSource: source);

    private readonly SaveRubricValidator _validator = new();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("AI")]
    [InlineData("teacher")]
    [InlineData("TEACHER")]
    public void FinalAnswerSource_AllowedValues_Pass(string? source)
        => _validator.Validate(Input(source)).IsValid.Should().BeTrue();

    [Theory]
    [InlineData("HACK")]
    [InlineData("GIAO_VIEN")]
    public void FinalAnswerSource_UnknownValue_Fails(string source)
    {
        var result = _validator.Validate(Input(source));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().ContainSingle(e => e.PropertyName == nameof(SaveRubricInput.FinalAnswerSource));
    }

    [Fact]
    public void EmptyAssignmentId_Fails()
        => _validator.Validate(Input(assignmentId: Guid.Empty)).IsValid.Should().BeFalse();
}
