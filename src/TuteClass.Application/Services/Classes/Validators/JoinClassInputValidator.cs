using FluentValidation;
using TuteClass.Application.Services.Classes.Models;

namespace TuteClass.Application.Services.Classes.Validators;

public sealed class JoinClassInputValidator : AbstractValidator<JoinClassInput>
{
    public JoinClassInputValidator()
    {
        RuleFor(x => x.Invitation)
            .NotEmpty()
            .WithMessage("Invitation code or token is required.")
            .MaximumLength(128)
            .WithMessage("Invitation code or token must be 128 characters or fewer.");
    }
}

