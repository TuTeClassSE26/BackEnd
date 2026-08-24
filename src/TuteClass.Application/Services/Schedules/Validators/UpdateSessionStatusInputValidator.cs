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
            .When(input => string.Equals(
                input.Status,
                SessionStatus.Cancelled.ToString(),
                StringComparison.Ordinal));
    }
}
