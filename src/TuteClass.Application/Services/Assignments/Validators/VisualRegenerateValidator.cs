using FluentValidation;
using TuteClass.Application.Services.Assignments.Models;

namespace TuteClass.Application.Services.Assignments.Validators;

public sealed class VisualRegenerateValidator : AbstractValidator<VisualRegenerateInput>
{
    public VisualRegenerateValidator()
    {
        RuleFor(x => x.QuestionVersion).GreaterThan(0);
        RuleFor(x => x.SnapshotHash).NotEmpty().Matches("^[0-9a-f]{64}$");
        RuleFor(x => x.IdempotencyKey).NotEmpty().MaximumLength(200);
        RuleFor(x => x.SourceVisualId).NotEqual(Guid.Empty).When(x => x.SourceVisualId.HasValue);
        RuleFor(x => x.SourceVisualVersion).GreaterThan(0).When(x => x.SourceVisualVersion.HasValue);
        RuleFor(x => x.SourceVisualVersion).Must((input, _) => input.SourceVisualId.HasValue == input.SourceVisualVersion.HasValue)
            .WithMessage("Source visual c?n c? ID v? version.");
    }
}
