using FluentValidation;
using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Schedules.Validators;

public sealed class UpdateSessionStatusInputValidator : AbstractValidator<UpdateSessionStatusInput>
{
    public UpdateSessionStatusInputValidator()
    {
        RuleFor(input => input.CancellationReason)
            .MaximumLength(500)
            .When(input =>
                SessionStatusNormalizer.TryNormalize(input.Status, out var status) &&
                status == SessionStatus.Cancelled);
    }
}
