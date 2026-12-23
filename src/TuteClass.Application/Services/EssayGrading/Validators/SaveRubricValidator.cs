using FluentValidation;
using TuteClass.Application.Services.EssayGrading.Models;

namespace TuteClass.Application.Services.EssayGrading.Validators;

public sealed class SaveRubricValidator : AbstractValidator<SaveRubricInput>
{
    public SaveRubricValidator()
    {
        RuleFor(x => x.AssignmentId).NotEmpty();
        RuleFor(x => x.Steps).NotNull();
        RuleFor(x => x.FinalAnswerSource)
            .Must(source => string.IsNullOrWhiteSpace(source)
                || source.Equals("AI", StringComparison.OrdinalIgnoreCase)
                || source.Equals("TEACHER", StringComparison.OrdinalIgnoreCase))
            .WithMessage("FinalAnswerSource phải là AI hoặc TEACHER.");
    }
}
