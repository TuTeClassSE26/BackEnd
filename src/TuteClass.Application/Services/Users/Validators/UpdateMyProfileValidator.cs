using FluentValidation;
using TuteClass.Application.Services.Users.Models;

namespace TuteClass.Application.Services.Users.Validators;

public sealed class UpdateMyProfileValidator : AbstractValidator<UpdateMyProfileInput>
{
    private const int MinAgeYears = 5;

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
            .Must(dob => dob!.Value.Date <= DateTime.UtcNow.Date.AddYears(-MinAgeYears))
            .WithMessage($"Student must be at least {MinAgeYears} years old.")
            .Must(dob => dob!.Value.Date >= new DateTime(1900, 1, 1))
            .WithMessage("Date of birth is not valid.")
            .When(x => x.DateOfBirth.HasValue);
    }
}
