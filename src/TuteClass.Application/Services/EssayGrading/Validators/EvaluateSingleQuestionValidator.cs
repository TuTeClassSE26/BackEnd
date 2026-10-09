using FluentValidation;
using TuteClass.Application.Services.EssayGrading.Models;

namespace TuteClass.Application.Services.EssayGrading.Validators;

public sealed class EvaluateSingleQuestionValidator : AbstractValidator<EvaluateSingleQuestionInput>
{
    public EvaluateSingleQuestionValidator()
    {
        RuleFor(x => x.QuestionContent).NotEmpty();
    }
}
