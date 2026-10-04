using FluentValidation;
using TuteClass.Application.Services.EssayGrading.Models;

namespace TuteClass.Application.Services.EssayGrading.Validators;

public sealed class GenerateRubricValidator : AbstractValidator<GenerateRubricInput>
{
    public GenerateRubricValidator()
    {
        RuleFor(x => x.QuestionContent).NotEmpty();
    }
}
