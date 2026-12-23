using FluentAssertions;
using TuteClass.Application.Services.Tuition.Models;
using TuteClass.Application.Services.Tuition.Validators;
using Xunit;

namespace TuteClass.Application.UnitTests.Services.Tuition;

public sealed class TuitionInputValidatorTests
{
    [Fact]
    public void Dates_AllowInclusiveSameDay_RejectReversedDatesAndBlankReason()
    {
        var validator = new TuitionDatesInputValidator();
        var day = new DateOnly(2026, 10, 12);
        validator.Validate(new TuitionDatesInput(day, day, "Correct date")).IsValid.Should().BeTrue();
        validator.Validate(new TuitionDatesInput(day, day.AddDays(-1), "Correct date")).IsValid.Should().BeFalse();
        validator.Validate(new TuitionDatesInput(day, null, " ")).IsValid.Should().BeFalse();
        validator.Validate(new TuitionDatesInput(default, null, "Correct date")).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Settings_RejectUnsupportedTypeFractionalPriceAndInvalidCycle()
    {
        var validator = new TuitionSettingsPreviewInputValidator();
        validator.Validate(new TuitionSettingsPreviewInput("PerSession", 100000, 6)).IsValid.Should().BeTrue();
        validator.Validate(new TuitionSettingsPreviewInput("Unknown", 100000, 6)).IsValid.Should().BeFalse();
        validator.Validate(new TuitionSettingsPreviewInput("Monthly", 100000.5m, 6)).IsValid.Should().BeFalse();
        validator.Validate(new TuitionSettingsPreviewInput("PerSession", 100000, 0)).IsValid.Should().BeFalse();
    }
}
