using FluentAssertions;
using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Application.Services.Schedules.Validators;

namespace TuteClass.Application.UnitTests.Services.Schedules;

public sealed class UpdateSessionInputValidatorTests
{
    private readonly UpdateSessionInputValidator _validator = new();

    [Fact]
    public void Validate_ValidUtcInput_IsValid()
    {
        var start = Utc(2026, 8, 20, 1, 0);

        var result = _validator.Validate(new UpdateSessionInput(
            start,
            start.AddMinutes(90),
            "Room 202",
            "https://meet.example.com/class"));

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validate_NonUtcDates_IsInvalid()
    {
        var start = new DateTime(2026, 8, 20, 1, 0, 0, DateTimeKind.Unspecified);

        var result = _validator.Validate(new UpdateSessionInput(
            start,
            start.AddMinutes(90),
            null,
            null));

        result.Errors.Should().Contain(error => error.PropertyName == nameof(UpdateSessionInput.StartDateTime));
        result.Errors.Should().Contain(error => error.PropertyName == nameof(UpdateSessionInput.EndDateTime));
    }

    [Fact]
    public void Validate_EndNotAfterStart_IsInvalid()
    {
        var start = Utc(2026, 8, 20, 1, 0);

        var result = _validator.Validate(new UpdateSessionInput(
            start,
            start,
            null,
            null));

        result.IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData("not-a-url")]
    [InlineData("ftp://example.com/class")]
    public void Validate_InvalidMeetingLink_IsInvalid(string meetingLink)
    {
        var start = Utc(2026, 8, 20, 1, 0);

        var result = _validator.Validate(new UpdateSessionInput(
            start,
            start.AddMinutes(90),
            null,
            meetingLink));

        result.Errors.Should().Contain(error => error.PropertyName == nameof(UpdateSessionInput.MeetingLink));
    }

    [Fact]
    public void Validate_FieldsExceedStorageLimits_IsInvalid()
    {
        var start = Utc(2026, 8, 20, 1, 0);

        var result = _validator.Validate(new UpdateSessionInput(
            start,
            start.AddMinutes(90),
            new string('L', 256),
            $"https://example.com/{new string('a', 500)}"));

        result.Errors.Should().Contain(error => error.PropertyName == nameof(UpdateSessionInput.Location));
        result.Errors.Should().Contain(error => error.PropertyName == nameof(UpdateSessionInput.MeetingLink));
    }

    private static DateTime Utc(int year, int month, int day, int hour, int minute)
        => new(year, month, day, hour, minute, 0, DateTimeKind.Utc);
}
