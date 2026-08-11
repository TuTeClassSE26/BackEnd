using FluentValidation;
using TuteClass.Application.Services.Classes.Models;
using TuteClass.Domain.Entities.Classes;

namespace TuteClass.Application.Services.Classes.Validators;

public sealed class CreateClassInputValidator : AbstractValidator<CreateClassInput>
{
    public CreateClassInputValidator()
    {
        RuleFor(x => x.ClassName)
            .NotEmpty()
            .WithMessage("Class name is required.")
            .Must(x => !string.IsNullOrWhiteSpace(x))
            .WithMessage("Class name cannot consist of whitespace only.")
            .MaximumLength(255)
            .WithMessage("Class name must not exceed 255 characters.");

        RuleFor(x => x.SubjectId)
            .NotEmpty()
            .WithMessage("SubjectId is required.");

        RuleFor(x => x.GradeLevel)
            .NotEmpty()
            .WithMessage("Grade level is required.")
            .Must(GradeLevels.IsValid)
            .WithMessage("Grade level must be one of the allowed values: Grade6, Grade7, Grade8, Grade9, Grade10, Grade11, Grade12, University, College, Other.");

        RuleFor(x => x.Description)
            .MaximumLength(2000)
            .WithMessage("Description must not exceed 2000 characters.")
            .When(x => !string.IsNullOrEmpty(x.Description));

        RuleFor(x => x.ImageUrl)
            .MaximumLength(1000)
            .WithMessage("Image URL must not exceed 1000 characters.")
            .When(x => !string.IsNullOrEmpty(x.ImageUrl));
    }
}
