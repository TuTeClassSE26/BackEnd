using FluentValidation;
using TuteClass.Application.Services.Users.Models;

namespace TuteClass.Application.Services.Users.Validators;

public sealed class UpdateMyProfileValidator : AbstractValidator<UpdateMyProfileInput>
{
    public UpdateMyProfileValidator()
    {
        RuleFor(x => x.FullName)
            .NotEmpty()
            .MaximumLength(255);

        RuleFor(x => x.Phone)
            .MaximumLength(20)
            .When(x => !string.IsNullOrWhiteSpace(x.Phone));

        RuleFor(x => x.SchoolName)
            .MaximumLength(255)
            .When(x => !string.IsNullOrWhiteSpace(x.SchoolName));

        RuleFor(x => x.ParentName)
            .MaximumLength(255)
            .When(x => !string.IsNullOrWhiteSpace(x.ParentName));

        RuleFor(x => x.ParentPhone)
            .MaximumLength(20)
            .When(x => !string.IsNullOrWhiteSpace(x.ParentPhone));

        RuleFor(x => x.DateOfBirth)
            .LessThan(DateTime.UtcNow.Date.AddDays(1))
            .When(x => x.DateOfBirth.HasValue)
            .WithMessage("Date of birth cannot be in the future.");
    }
}
