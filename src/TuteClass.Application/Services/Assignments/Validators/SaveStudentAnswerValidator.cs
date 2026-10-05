using FluentValidation;
using TuteClass.Application.Services.Assignments.Models;

namespace TuteClass.Application.Services.Assignments.Validators;

public sealed class SaveStudentAnswerValidator : AbstractValidator<SaveStudentAnswerInput>
{
    public SaveStudentAnswerValidator()
    {
        RuleFor(x => x.SelectedOptionId).NotEqual(Guid.Empty).When(x => x.SelectedOptionId.HasValue);
    }
}
