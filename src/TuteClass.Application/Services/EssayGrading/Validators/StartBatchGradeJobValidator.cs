using FluentValidation;
using TuteClass.Application.Services.EssayGrading.Models;

namespace TuteClass.Application.Services.EssayGrading.Validators;

public sealed class StartBatchGradeJobValidator : AbstractValidator<StartBatchGradeJobInput>
{
    public StartBatchGradeJobValidator()
    {
        RuleFor(x => x.AssignmentId).NotEmpty();
    }
}
