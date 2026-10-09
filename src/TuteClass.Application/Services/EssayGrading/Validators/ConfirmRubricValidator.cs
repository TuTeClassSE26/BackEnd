using FluentValidation;
using TuteClass.Application.Services.EssayGrading.Models;

namespace TuteClass.Application.Services.EssayGrading.Validators;

public sealed class ConfirmRubricValidator : AbstractValidator<ConfirmRubricInput>
{
    public ConfirmRubricValidator()
    {
        RuleFor(x => x.RubricId).NotEmpty();
    }
}
