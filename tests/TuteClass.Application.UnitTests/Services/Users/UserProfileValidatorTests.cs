using FluentAssertions;
using TuteClass.Application.Services.Users.Models;
using TuteClass.Application.Services.Users.Validators;

namespace TuteClass.Application.UnitTests.Services.Users;

public sealed class UserProfileValidatorTests
{
    [Fact]
    public async Task UpdateMyProfile_Valid_Passes()
    {
        var result = await new UpdateMyProfileValidator().ValidateAsync(
            new UpdateMyProfileInput("Name", "0901", null, null, null, null));

        result.IsValid.Should().BeTrue();
    }

    // 20:00 UTC on 18/12/2026 is already 03:00 on 19/12/2026 in Vietnam.
    private static readonly DateTime EarlyVietnamMorningUtc = new(2026, 12, 18, 20, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task UpdateMyProfile_FifthBirthdayToday_InVietnam_PassesBeforeUtcCatchesUp()
    {
        var result = await new UpdateMyProfileValidator(() => EarlyVietnamMorningUtc).ValidateAsync(
            new UpdateMyProfileInput("Name", null, new DateTime(2021, 12, 19), null, null, null));

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateMyProfile_FifthBirthdayTomorrow_InVietnam_Fails()
    {
        var result = await new UpdateMyProfileValidator(() => EarlyVietnamMorningUtc).ValidateAsync(
            new UpdateMyProfileInput("Name", null, new DateTime(2021, 12, 20), null, null, null));

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task ChangePassword_SamePasswords_Fails()
    {
        var result = await new ChangePasswordValidator().ValidateAsync(
            new ChangePasswordInput("SamePass1!", "SamePass1!", "refresh-token"));

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task ChangePassword_WeakPassword_Fails()
    {
        var result = await new ChangePasswordValidator().ValidateAsync(
            new ChangePasswordInput("OldPassword1!", "weakpass", "refresh-token"));

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task ChangePassword_StrongPassword_Passes()
    {
        var result = await new ChangePasswordValidator().ValidateAsync(
            new ChangePasswordInput("OldPassword1!", "NewPassword1!", "refresh-token"));

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task ChangePassword_MissingRefreshToken_Fails()
    {
        var result = await new ChangePasswordValidator().ValidateAsync(
            new ChangePasswordInput("OldPassword1!", "NewPassword1!", ""));

        result.IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData("image/png")]
    [InlineData("IMAGE/JPEG")]
    public async Task ChangeAvatar_AllowedTypes_Pass(string contentType)
    {
        await using var stream = new MemoryStream([1]);
        var result = await new ChangeAvatarValidator().ValidateAsync(
            new ChangeAvatarInput(stream, "a.png", contentType));

        result.IsValid.Should().BeTrue();
    }
}
