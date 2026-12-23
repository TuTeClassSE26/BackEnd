using FluentValidation;
using TuteClass.Application.Services.Tuition.Models;

namespace TuteClass.Application.Services.Tuition.Validators;

public sealed class TuitionSettingsPreviewInputValidator : AbstractValidator<TuitionSettingsPreviewInput>
{
    public TuitionSettingsPreviewInputValidator()
    {
        RuleFor(x => x.FeeType).Must(value => value is "Monthly" or "PerSession" or "Free");
        RuleFor(x => x.FeeAmount).InclusiveBetween(0, 9999999999m).Must(value => decimal.Truncate(value) == value);
        RuleFor(x => x.CycleSessions).InclusiveBetween(1, 10000);
    }
}
