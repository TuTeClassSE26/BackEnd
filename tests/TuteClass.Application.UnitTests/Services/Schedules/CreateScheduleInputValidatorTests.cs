using FluentAssertions;
using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Application.Services.Schedules.Validators;

namespace TuteClass.Application.UnitTests.Services.Schedules;

public sealed class CreateScheduleInputValidatorTests
{
    private readonly CreateScheduleInputValidator _validator = new();

    private static CreateScheduleInput Input(string? location, string? meetingLink) => new(
        ClassId: Guid.NewGuid(),
        DailySchedules: [new DayScheduleInput(DayOfWeek.Monday, [new TimeSlotInput("18:00", "19:30")])],
        IsRecurring: false,
        StartDate: new DateTime(2026, 12, 7, 0, 0, 0, DateTimeKind.Utc),
        Location: location,
        MeetingLink: meetingLink);

    [Theory]
    [InlineData("12 Nguyễn Huệ, Quận 1", null)]
    [InlineData(null, "https://meet.google.com/abc-defg-hij")]
    [InlineData("Phòng 101", "http://zoom.us/j/123")]
    [InlineData(null, null)]
    public void Accepts_offline_online_and_hybrid_venues(string? location, string? meetingLink)
    {
        _validator.Validate(Input(location, meetingLink)).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("meet.google.com/abc")]
    [InlineData("ftp://files.example.com/room")]
    [InlineData("không phải link")]
    public void Rejects_a_meeting_link_that_is_not_http_or_https(string meetingLink)
    {
        var result = _validator.Validate(Input(null, meetingLink));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(error => error.PropertyName == nameof(CreateScheduleInput.MeetingLink));
    }
}
