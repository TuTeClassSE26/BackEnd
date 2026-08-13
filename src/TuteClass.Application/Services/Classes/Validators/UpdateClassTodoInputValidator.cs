using FluentValidation;
using TuteClass.Application.Services.Classes.Models;

namespace TuteClass.Application.Services.Classes.Validators;

public sealed class UpdateClassTodoInputValidator : AbstractValidator<UpdateClassTodoInput>
{
    public UpdateClassTodoInputValidator()
    {
        RuleFor(x => x.Title)
            .NotEmpty()
            .MaximumLength(500);
    }
}
