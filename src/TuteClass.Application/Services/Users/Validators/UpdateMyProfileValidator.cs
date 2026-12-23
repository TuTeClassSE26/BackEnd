using FluentValidation;
using TuteClass.Application.Common.Time;
using TuteClass.Application.Services.Users.Models;

namespace TuteClass.Application.Services.Users.Validators;

public sealed class UpdateMyProfileValidator : AbstractValidator<UpdateMyProfileInput>
{
    private const int MinAgeYears = 5;

    public UpdateMyProfileValidator() : this(() => DateTime.UtcNow)
    {
    }

    /// <summary>Test seam: <paramref name="utcNow"/> supplies the current UTC instant.</summary>
    internal UpdateMyProfileValidator(Func<DateTime> utcNow)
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

        // "Today" is the Vietnam calendar day, the same day the profile form limits the date picker to.
        // UTC would still be yesterday between 00:00 and 07:00 Vietnam time and reject a valid birthday.
        RuleFor(x => x.DateOfBirth)
            .Must(dob => dob!.Value.Date <= VietnamDateTime.ToLocalDateTime(utcNow()).Date.AddYears(-MinAgeYears))
            .WithMessage($"Student must be at least {MinAgeYears} years old.")
            .Must(dob => dob!.Value.Date >= new DateTime(1900, 1, 1))
            .WithMessage("Date of birth is not valid.")
            .When(x => x.DateOfBirth.HasValue);
    }
}
