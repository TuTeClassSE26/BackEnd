using FluentValidation;
using TuteClass.Application.Services.Classes.Models;

namespace TuteClass.Application.Services.Classes.Validators;

public sealed class ChangeStudentClassInputValidator : AbstractValidator<ChangeStudentClassInput>
{
    public ChangeStudentClassInputValidator()
    {
        RuleFor(x => x.TargetClassId)
            .NotEmpty()
            .WithMessage("Target class id is required.");
    }
}
