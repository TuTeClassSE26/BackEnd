using FluentValidation;
using TuteClass.Application.Services.EssayGrading.Models;

namespace TuteClass.Application.Services.EssayGrading.Validators;

public sealed class OcrProcessValidator : AbstractValidator<OcrProcessInput>
{
    public OcrProcessValidator()
    {
        RuleFor(x => x).Must(x => !string.IsNullOrWhiteSpace(x.ImageUrl) || !string.IsNullOrWhiteSpace(x.Base64Data)).WithMessage("An image URL or base64 image is required.");
    }
}
