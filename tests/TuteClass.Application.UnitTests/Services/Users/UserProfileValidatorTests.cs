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

    [Fact]
    public async Task ChangePassword_SamePasswords_Fails()
    {
        var result = await new ChangePasswordValidator().ValidateAsync(
            new ChangePasswordInput("samepass1", "samepass1"));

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
