using FluentValidation;
using TuteClass.Application.Services.EssayGrading.Models;

namespace TuteClass.Application.Services.EssayGrading.Validators;

public sealed class BatchRubricGenerateValidator : AbstractValidator<BatchRubricGenerateInput>
{
    public BatchRubricGenerateValidator()
    {
        RuleFor(x => x).Must(x => x.JobId is not null || x.AssignmentId is not null).WithMessage("JobId or AssignmentId is required.");
    }
}
