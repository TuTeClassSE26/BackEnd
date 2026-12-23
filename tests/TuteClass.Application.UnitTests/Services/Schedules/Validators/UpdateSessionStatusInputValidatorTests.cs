using FluentAssertions;
using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Application.Services.Schedules.Validators;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Schedules.Validators;

public sealed class UpdateSessionStatusInputValidatorTests
{
    private readonly UpdateSessionStatusInputValidator _sut = new();

    [Fact]
    public void Cancelled_ReasonAtStorageLimit_IsValid()
    {
        var result = _sut.Validate(new UpdateSessionStatusInput(
            SessionStatus.Cancelled.ToString(),
            new string('a', 500)));

        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("cancelled")]
    [InlineData("CANCELLED")]
    [InlineData(" Cancelled ")]
    public void CancelledVariant_ReasonOverStorageLimit_IsInvalid(string status)
    {
        var result = _sut.Validate(new UpdateSessionStatusInput(
            status,
            new string('a', 501)));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().ContainSingle(error =>
            error.PropertyName == nameof(UpdateSessionStatusInput.CancellationReason));
    }

    [Fact]
    public void Scheduled_IgnoresCancellationReason()
    {
        var result = _sut.Validate(new UpdateSessionStatusInput(
            SessionStatus.Scheduled.ToString(),
            new string('a', 501)));

        result.IsValid.Should().BeTrue();
    }
}
