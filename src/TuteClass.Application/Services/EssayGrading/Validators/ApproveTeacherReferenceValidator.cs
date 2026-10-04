using FluentValidation;
using TuteClass.Application.Services.EssayGrading.Models;

namespace TuteClass.Application.Services.EssayGrading.Validators;

public sealed class ApproveTeacherReferenceValidator : AbstractValidator<ApproveTeacherReferenceInput>
{
    public ApproveTeacherReferenceValidator()
    {
        RuleFor(x => x.ExpectedVersion).GreaterThanOrEqualTo(0);
        RuleFor(x => x.JobId).NotEmpty();
        RuleFor(x => x.RawSolution).NotEmpty();
    }
}
