using FluentValidation;
using TuteClass.Application.Services.Assignments.Models;

namespace TuteClass.Application.Services.Assignments.Validators;

public sealed class ConfirmGradeAnswerValidator : AbstractValidator<ConfirmGradeAnswerInput>
{
    public ConfirmGradeAnswerValidator()
    {
        RuleFor(x => x.FinalScore).GreaterThanOrEqualTo(0);
    }
}
