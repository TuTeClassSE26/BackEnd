using FluentAssertions;
using Moq;
using TuteClass.Application.Services.Classes.Models;
using TuteClass.Application.Services.Classes.Validators;

namespace TuteClass.Application.UnitTests.Services.Classes;

public sealed class UploadClassImageInputValidatorTests
{
    private readonly UploadClassImageInputValidator _validator = new();

    [Theory]
    [InlineData("banner.jpg", "image/jpeg")]
    [InlineData("banner.jpeg", "image/jpeg")]
    [InlineData("logo.png", "image/png")]
    [InlineData("photo.webp", "image/webp")]
    public void Validate_ValidImages_ShouldNotHaveErrors(string fileName, string contentType)
    {
        using var stream = new MemoryStream(new byte[] { 1, 2, 3 });
        var input = new UploadClassImageInput(stream, fileName, contentType);

        var result = _validator.Validate(input);

        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("script.exe", "application/x-msdownload")]
    [InlineData("document.pdf", "application/pdf")]
    [InlineData("vector.svg", "image/svg+xml")]
    [InlineData("notes.txt", "text/plain")]
    public void Validate_UnsupportedFileExtensions_ShouldHaveValidationError(string fileName, string contentType)
    {
        using var stream = new MemoryStream(new byte[] { 1, 2, 3 });
        var input = new UploadClassImageInput(stream, fileName, contentType);

        var result = _validator.Validate(input);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(UploadClassImageInput.FileName));
    }

    [Theory]
    [InlineData("image.jpg", "application/pdf")]
    [InlineData("image.png", "text/html")]
    public void Validate_UnsupportedContentType_ShouldHaveValidationError(string fileName, string contentType)
    {
        using var stream = new MemoryStream(new byte[] { 1, 2, 3 });
        var input = new UploadClassImageInput(stream, fileName, contentType);

        var result = _validator.Validate(input);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(UploadClassImageInput.ContentType));
    }

    [Fact]
    public void Validate_EmptyFileName_ShouldHaveValidationError()
    {
        using var stream = new MemoryStream(new byte[] { 1, 2, 3 });
        var input = new UploadClassImageInput(stream, "", "image/jpeg");

        var result = _validator.Validate(input);

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validate_UnreadableContent_ShouldHaveValidationError()
    {
        var stream = new Mock<Stream>();
        stream.Setup(x => x.CanRead).Returns(false);
        var input = new UploadClassImageInput(stream.Object, "banner.jpg", "image/jpeg");

        var result = _validator.Validate(input);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == nameof(UploadClassImageInput.Content));
    }
}
