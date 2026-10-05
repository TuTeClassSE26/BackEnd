using FluentValidation;
using TuteClass.Application.Services.Assignments.Models;

namespace TuteClass.Application.Services.Assignments.Validators;

public sealed class SaveTeacherAttemptGradesValidator : AbstractValidator<SaveTeacherAttemptGradesInput>
{
    public SaveTeacherAttemptGradesValidator()
    {
        RuleFor(x => x.QuestionGrades).NotNull();
    }
}
