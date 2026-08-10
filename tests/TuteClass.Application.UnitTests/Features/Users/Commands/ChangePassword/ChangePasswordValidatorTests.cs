using FluentAssertions;
using TuteClass.Application.Features.Users.Commands.ChangePassword;

namespace TuteClass.Application.UnitTests.Features.Users.Commands.ChangePassword;

/// <summary>Unit tests cho ChangePasswordValidator.</summary>
public sealed class ChangePasswordValidatorTests
{
    private readonly ChangePasswordValidator _validator = new();

    /// <summary>
    /// Trường hợp: CurrentPassword và NewPassword hợp lệ (≥ 8, khác nhau).
    /// Kết quả: IsValid = true.
    /// </summary>
    [Fact]
    public async Task Validate_ValidCommand_Passes()
    {
        var result = await _validator.ValidateAsync(new ChangePasswordCommand("oldpass1", "newpass12"));

        result.IsValid.Should().BeTrue();
    }

    /// <summary>
    /// Trường hợp: CurrentPassword null / rỗng / whitespace.
    /// Kết quả: IsValid = false; lỗi CurrentPassword.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Validate_EmptyCurrentPassword_Fails(string? current)
    {
        var result = await _validator.ValidateAsync(new ChangePasswordCommand(current!, "newpass12"));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(ChangePasswordCommand.CurrentPassword));
    }

    /// <summary>
    /// Trường hợp: NewPassword ngắn hơn 8 ký tự.
    /// Kết quả: IsValid = false; lỗi NewPassword.
    /// </summary>
    [Fact]
    public async Task Validate_NewPasswordTooShort_Fails()
    {
        var result = await _validator.ValidateAsync(new ChangePasswordCommand("oldpass1", "short"));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(ChangePasswordCommand.NewPassword));
    }

    /// <summary>
    /// Trường hợp: NewPassword trùng CurrentPassword.
    /// Kết quả: IsValid = false; lỗi NewPassword (message chứa "different").
    /// </summary>
    [Fact]
    public async Task Validate_NewPasswordSameAsCurrent_Fails()
    {
        var result = await _validator.ValidateAsync(new ChangePasswordCommand("samepass1", "samepass1"));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e =>
            e.PropertyName == nameof(ChangePasswordCommand.NewPassword)
            && e.ErrorMessage.Contains("different", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Trường hợp: NewPassword dài hơn 128 ký tự.
    /// Kết quả: IsValid = false; lỗi NewPassword.
    /// </summary>
    [Fact]
    public async Task Validate_NewPasswordTooLong_Fails()
    {
        var result = await _validator.ValidateAsync(
            new ChangePasswordCommand("oldpass1", new string('a', 129)));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(ChangePasswordCommand.NewPassword));
    }
}
