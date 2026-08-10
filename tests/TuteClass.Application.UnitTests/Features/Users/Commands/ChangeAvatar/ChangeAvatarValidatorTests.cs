using FluentAssertions;
using TuteClass.Application.Features.Users.Commands.ChangeAvatar;

namespace TuteClass.Application.UnitTests.Features.Users.Commands.ChangeAvatar;

/// <summary>Unit tests cho ChangeAvatarValidator.</summary>
public sealed class ChangeAvatarValidatorTests
{
    private readonly ChangeAvatarValidator _validator = new();

    /// <summary>
    /// Trường hợp: ContentType thuộc whitelist (jpeg/png/webp/gif), kể cả chữ hoa.
    /// Kết quả: IsValid = true.
    /// </summary>
    [Theory]
    [InlineData("image/jpeg")]
    [InlineData("image/png")]
    [InlineData("image/webp")]
    [InlineData("image/gif")]
    [InlineData("IMAGE/PNG")]
    public async Task Validate_AllowedContentType_Passes(string contentType)
    {
        await using var stream = new MemoryStream([1, 2, 3]);
        var command = new ChangeAvatarCommand(stream, "avatar.png", contentType);

        var result = await _validator.ValidateAsync(command);

        result.IsValid.Should().BeTrue();
    }

    /// <summary>
    /// Trường hợp: FileName rỗng.
    /// Kết quả: IsValid = false; lỗi FileName.
    /// </summary>
    [Fact]
    public async Task Validate_EmptyFileName_Fails()
    {
        await using var stream = new MemoryStream([1, 2, 3]);
        var command = new ChangeAvatarCommand(stream, "", "image/png");

        var result = await _validator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(ChangeAvatarCommand.FileName));
    }

    /// <summary>
    /// Trường hợp: ContentType không hỗ trợ (vd. image/bmp).
    /// Kết quả: IsValid = false; lỗi ContentType.
    /// </summary>
    [Fact]
    public async Task Validate_UnsupportedContentType_Fails()
    {
        await using var stream = new MemoryStream([1, 2, 3]);
        var command = new ChangeAvatarCommand(stream, "avatar.bmp", "image/bmp");

        var result = await _validator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e =>
            e.PropertyName == nameof(ChangeAvatarCommand.ContentType)
            && e.ErrorMessage.Contains("jpeg", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Trường hợp: ContentType rỗng.
    /// Kết quả: IsValid = false; lỗi ContentType.
    /// </summary>
    [Fact]
    public async Task Validate_EmptyContentType_Fails()
    {
        await using var stream = new MemoryStream([1, 2, 3]);
        var command = new ChangeAvatarCommand(stream, "avatar.png", "");

        var result = await _validator.ValidateAsync(command);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(ChangeAvatarCommand.ContentType));
    }
}
