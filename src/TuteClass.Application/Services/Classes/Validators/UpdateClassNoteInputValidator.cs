using FluentValidation;
using TuteClass.Application.Services.Classes.Models;

namespace TuteClass.Application.Services.Classes.Validators;

public sealed class UpdateClassNoteInputValidator : AbstractValidator<UpdateClassNoteInput>
{
    public UpdateClassNoteInputValidator()
    {
        RuleFor(x => x.Content)
            .NotEmpty()
            .MaximumLength(2000);
    }
}
