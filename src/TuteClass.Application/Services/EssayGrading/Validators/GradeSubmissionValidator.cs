using FluentValidation;
using TuteClass.Application.Services.EssayGrading.Models;

namespace TuteClass.Application.Services.EssayGrading.Validators;

public sealed class GradeSubmissionValidator : AbstractValidator<GradeSubmissionInput>
{
    public GradeSubmissionValidator()
    {
        RuleFor(x => x.SubmissionIdOrAttemptId).NotEmpty();
    }
}
