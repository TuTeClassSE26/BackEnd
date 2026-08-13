using FluentValidation;
using TuteClass.Application.Services.Classes.Models;

namespace TuteClass.Application.Services.Classes.Validators;

public sealed class CreateClassTodoInputValidator : AbstractValidator<CreateClassTodoInput>
{
    public CreateClassTodoInputValidator()
    {
        RuleFor(x => x.Title)
            .NotEmpty()
            .MaximumLength(500);
    }
}
