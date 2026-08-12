using FluentValidation;
using TuteClass.Application.Services.Classes.Models;

namespace TuteClass.Application.Services.Classes.Validators;

public sealed class UploadClassImageInputValidator : AbstractValidator<UploadClassImageInput>
{
    private static readonly HashSet<string> AllowedContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg",
        "image/jpg",
        "image/png",
        "image/webp"
    };

    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg",
        ".jpeg",
        ".png",
        ".webp"
    };

    public UploadClassImageInputValidator()
    {
        RuleFor(x => x.Content)
            .NotNull()
            .Must(stream => stream is { CanRead: true })
            .WithMessage("Class image file is required.");

        RuleFor(x => x.FileName)
            .NotEmpty()
            .WithMessage("File name is required.")
            .Must(BeAllowedExtension)
            .WithMessage("File type is not supported. Only JPG, PNG, and WebP images are allowed.");

        RuleFor(x => x.ContentType)
            .NotEmpty()
            .WithMessage("Content type is required.")
            .Must(BeAllowedContentType)
            .WithMessage("Content type is not supported. Only image/jpeg, image/png, and image/webp are allowed.");
    }

    private static bool BeAllowedExtension(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return false;
        var ext = Path.GetExtension(fileName);
        return !string.IsNullOrEmpty(ext) && AllowedExtensions.Contains(ext);
    }

    private static bool BeAllowedContentType(string contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType)) return false;
        return AllowedContentTypes.Contains(contentType.Trim());
    }
}
