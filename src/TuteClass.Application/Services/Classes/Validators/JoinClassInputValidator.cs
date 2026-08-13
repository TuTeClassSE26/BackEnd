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
            .MaximumLength(2048)
            .WithMessage("Invitation code, token, or link must be 2048 characters or fewer.");
    }
}

