using FluentAssertions;
using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Application.Services.Schedules.Validators;

namespace TuteClass.Application.UnitTests.Services.Schedules.Validators;

public sealed class ConvertToRecurringInputValidatorTests
{
    private readonly ConvertToRecurringInputValidator _sut = new();

    [Fact]
    public void Valid_Occurrences_Passes()
    {
        var result = _sut.Validate(new ConvertToRecurringInput(
            [DayOfWeek.Monday],
            "19:00",
            "20:30",
            new DateTime(2026, 8, 24),
            "Occurrences",
            8,
            null,
            null,
            null));

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public void MissingStartDate_Fails()
    {
        var result = _sut.Validate(new ConvertToRecurringInput(
            [DayOfWeek.Monday],
            "19:00",
            "20:30",
            default,
            "Occurrences",
            8,
            null,
            null,
            null));

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void OccurrencesOutOfRange_Fails()
    {
        var result = _sut.Validate(new ConvertToRecurringInput(
            [DayOfWeek.Monday],
            "19:00",
            "20:30",
            new DateTime(2026, 8, 24),
            "Occurrences",
            51,
            null,
            null,
            null));

        result.IsValid.Should().BeFalse();
    }
}
