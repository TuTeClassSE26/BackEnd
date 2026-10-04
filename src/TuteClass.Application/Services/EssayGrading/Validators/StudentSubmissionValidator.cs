using FluentValidation;
using TuteClass.Application.Services.EssayGrading.Models;

namespace TuteClass.Application.Services.EssayGrading.Validators;

public sealed class StudentSubmissionValidator : AbstractValidator<StudentSubmissionInput>
{
    public StudentSubmissionValidator()
    {
        RuleFor(x => x.StudentId).NotEmpty();
        RuleFor(x => x.AssignmentId).NotEmpty();
    }
}
