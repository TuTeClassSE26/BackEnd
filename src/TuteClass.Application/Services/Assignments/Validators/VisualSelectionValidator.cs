using FluentValidation;
using TuteClass.Application.Services.Assignments.Models;

namespace TuteClass.Application.Services.Assignments.Validators;

public sealed class VisualSelectionValidator : AbstractValidator<VisualSelectionInput>
{
    public VisualSelectionValidator()
    {
        RuleFor(x => x.QuestionVersion).GreaterThan(0);
        RuleFor(x => x.SnapshotHash).NotEmpty().Matches("^[0-9a-f]{64}$");
        RuleFor(x => x.VisualId).NotEmpty();
        RuleFor(x => x.VisualVersion).GreaterThan(0);
        RuleFor(x => x.ExpectedOutputHash).Matches("^[0-9a-f]{64}$").When(x => x.ExpectedOutputHash is not null);
    }
}
