using FluentValidation;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Services.Classes.Models;

namespace TuteClass.Application.Services.Classes.Validators;

public sealed class GenerateClassInvitationValidator : AbstractValidator<GenerateClassInvitationInput>
{
    public GenerateClassInvitationValidator(IDateTime dateTime)
    {
        RuleFor(x => x.MaxUses)
            .GreaterThan(0)
            .When(x => x.MaxUses.HasValue)
            .WithMessage("MaxUses must be greater than 0 when provided.");

        RuleFor(x => x.ExpiresAt)
            .Must(expiresAt => expiresAt is null || expiresAt.Value > dateTime.UtcNow)
            .WithMessage("ExpiresAt must be in the future when provided.");
    }
}
