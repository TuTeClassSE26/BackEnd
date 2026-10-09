using FluentValidation;
using TuteClass.Application.Services.EssayGrading.Models;

namespace TuteClass.Application.Services.EssayGrading.Validators;

public sealed class ReferenceVersionValidator : AbstractValidator<ReferenceVersionInput>
{
    public ReferenceVersionValidator()
    {
        RuleFor(x => x.ExpectedVersion).GreaterThanOrEqualTo(0);
    }
}
