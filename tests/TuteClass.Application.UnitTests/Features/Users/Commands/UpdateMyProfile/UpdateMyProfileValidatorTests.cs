using FluentAssertions;
using TuteClass.Application.Features.Users.Commands.UpdateMyProfile;

namespace TuteClass.Application.UnitTests.Features.Users.Commands.UpdateMyProfile;

/// <summary>Unit tests cho UpdateMyProfileValidator (validate input trước khi vào Handler).</summary>
public sealed class UpdateMyProfileValidatorTests
{
    private readonly UpdateMyProfileValidator _validator = new();

    /// <summary>
    /// Trường hợp: command hợp lệ (FullName, Phone, DOB hợp lệ).
    /// Kết quả: IsValid = true.
    /// </summary>
    [Fact]
    public async Task Validate_ValidCommand_Passes()
    {
        var command = ValidCommand();

        var result = await _validator.ValidateAsync(command);

        result.IsValid.Should().BeTrue();
    }

    /// <summary>
    /// Trường hợp: FullName null / rỗng / chỉ khoảng trắng.
    /// Kết quả: IsValid = false; lỗi trên property FullName.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Validate_EmptyFullName_Fails(string? fullName)
    {
        var command = ValidCommand() with { FullName = fullName! };

        var result = await _validator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(UpdateMyProfileCommand.FullName));
    }

    /// <summary>
    /// Trường hợp: FullName dài hơn 255 ký tự.
    /// Kết quả: IsValid = false; lỗi FullName.
    /// </summary>
    [Fact]
    public async Task Validate_FullNameTooLong_Fails()
    {
        var command = ValidCommand() with { FullName = new string('a', 256) };

        var result = await _validator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(UpdateMyProfileCommand.FullName));
    }

    /// <summary>
    /// Trường hợp: Phone dài hơn 20 ký tự.
    /// Kết quả: IsValid = false; lỗi Phone.
    /// </summary>
    [Fact]
    public async Task Validate_PhoneTooLong_Fails()
    {
        var command = ValidCommand() with { Phone = new string('1', 21) };

        var result = await _validator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(UpdateMyProfileCommand.Phone));
    }

    /// <summary>
    /// Trường hợp: DateOfBirth ở tương lai.
    /// Kết quả: IsValid = false; lỗi DateOfBirth (message chứa "future").
    /// </summary>
    [Fact]
    public async Task Validate_FutureDateOfBirth_Fails()
    {
        var command = ValidCommand() with { DateOfBirth = DateTime.UtcNow.Date.AddDays(2) };

        var result = await _validator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e =>
            e.PropertyName == nameof(UpdateMyProfileCommand.DateOfBirth)
            && e.ErrorMessage.Contains("future", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Trường hợp: BankAccountNumber dài hơn 50 ký tự.
    /// Kết quả: IsValid = false; lỗi BankAccountNumber.
    /// </summary>
    [Fact]
    public async Task Validate_BankAccountNumberTooLong_Fails()
    {
        var command = ValidCommand() with { BankAccountNumber = new string('9', 51) };

        var result = await _validator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(UpdateMyProfileCommand.BankAccountNumber));
    }

    private static UpdateMyProfileCommand ValidCommand() =>
        new(
            FullName: "Nguyen Van A",
            Phone: "0901234567",
            BankAccountNumber: null,
            BankName: null,
            BankAccountHolderName: null,
            DateOfBirth: new DateTime(2005, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            SchoolName: "THPT A",
            ParentName: "Parent",
            ParentPhone: "0912345678");
}
