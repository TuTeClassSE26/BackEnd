using FluentAssertions;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Application.Services.Schedules.Validators;

namespace TuteClass.Application.UnitTests.Services.Schedules;

public sealed class UpdatePatternInputValidatorTests
{
    private readonly UpdatePatternInputValidator _sut = new(
        Mock.Of<IDateTime>(value =>
            value.UtcNow == new DateTime(2026, 8, 24, 16, 0, 0, DateTimeKind.Utc)));

    [Fact]
    public void ValidOccurrencesInput_Passes()
    {
        var result = _sut.Validate(ValidInput());

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public void InvalidRepeatType_Fails()
    {
        var input = ValidInput() with { RepeatType = "Weekly" };

        var result = _sut.Validate(input);

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void InvalidMeetingLink_Fails()
    {
        var input = ValidInput() with { MeetingLink = "not-a-url" };

        var result = _sut.Validate(input);

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void UntilDateFallback_UsesVietnamCivilDateNearUtcMidnight()
    {
        var validator = new UpdatePatternInputValidator(
            Mock.Of<IDateTime>(value =>
                value.UtcNow == new DateTime(2026, 8, 24, 18, 0, 0, DateTimeKind.Utc)));
        var input = ValidInput() with
        {
            RepeatType = "UntilDate",
            Occurrences = null,
            EffectiveFrom = null,
            StartDate = null,
            EndDate = new DateTime(2026, 8, 25)
        };

        var result = validator.Validate(input);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(error => error.ErrorMessage == "EndDate must be after StartDate.");
    }

    private static UpdatePatternInput ValidInput()
        => new(
            [DayOfWeek.Monday],
            "08:00",
            "09:30",
            "Occurrences",
            4,
            null,
            "Phong 1",
            "https://meet.example.com/a",
            new DateTime(2026, 8, 24),
            null);
}
