using FluentValidation;
using TuteClass.Application.Services.Assignments.Models;

namespace TuteClass.Application.Services.Assignments.Validators;

public sealed class SaveAttemptAnnotationsValidator : AbstractValidator<SaveAttemptAnnotationsInput>
{
    public SaveAttemptAnnotationsValidator()
    {
        RuleFor(x => x.ExpectedRevision).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Layers).NotNull();
    }
}
