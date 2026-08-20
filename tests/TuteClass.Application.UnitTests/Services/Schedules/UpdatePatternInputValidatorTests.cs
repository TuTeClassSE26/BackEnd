using FluentAssertions;
using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Application.Services.Schedules.Validators;

namespace TuteClass.Application.UnitTests.Services.Schedules;

public sealed class UpdatePatternInputValidatorTests
{
    private readonly UpdatePatternInputValidator _sut = new();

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
