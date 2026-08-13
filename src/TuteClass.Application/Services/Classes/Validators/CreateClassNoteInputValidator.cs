using FluentValidation;
using TuteClass.Application.Services.Classes.Models;

namespace TuteClass.Application.Services.Classes.Validators;

public sealed class CreateClassNoteInputValidator : AbstractValidator<CreateClassNoteInput>
{
    public CreateClassNoteInputValidator()
    {
        RuleFor(x => x.Content)
            .NotEmpty()
            .MaximumLength(2000);
    }
}
