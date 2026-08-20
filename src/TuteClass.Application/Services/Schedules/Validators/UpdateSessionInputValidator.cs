using FluentValidation;
using TuteClass.Application.Services.Schedules.Models;

namespace TuteClass.Application.Services.Schedules.Validators;

public sealed class UpdateSessionInputValidator : AbstractValidator<UpdateSessionInput>
{
    public UpdateSessionInputValidator()
    {
        RuleFor(x => x.StartDateTime)
            .NotEmpty()
            .Must(value => value.Kind == DateTimeKind.Utc)
            .WithMessage("StartDateTime must be an ISO-8601 UTC value.");

        RuleFor(x => x.EndDateTime)
            .NotEmpty()
            .Must(value => value.Kind == DateTimeKind.Utc)
            .WithMessage("EndDateTime must be an ISO-8601 UTC value.");

        RuleFor(x => x)
            .Must(x => x.EndDateTime > x.StartDateTime)
            .WithMessage("EndDateTime must be after StartDateTime.");

        RuleFor(x => x.Location)
            .MaximumLength(255);

        RuleFor(x => x.MeetingLink)
            .MaximumLength(500)
            .Must(BeValidHttpUrl)
            .WithMessage("MeetingLink must be a valid HTTP or HTTPS URL.");
    }

    private static bool BeValidHttpUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        return Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
               (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }
}
