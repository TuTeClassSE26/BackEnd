using FluentValidation;
using TuteClass.Application.Services.Subscriptions.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Subscriptions.Validators;

public sealed class UpdateServicePlanValidator : AbstractValidator<UpdateServicePlanInput>
{
    public UpdateServicePlanValidator()
    {
        RuleFor(x => x.PlanCode).IsInEnum().NotEqual(ServicePlanCode.Free);
        RuleFor(x => x.PriceVnd).InclusiveBetween(0, 1_000_000_000);
        RuleFor(x => x.PriceVnd).GreaterThan(0).When(x => x.IsAvailable);
        RuleFor(x => x.AiCreditQuota!.Value).InclusiveBetween(0, 100_000_000).When(x => x.AiCreditQuota.HasValue)
            .WithMessage("Điểm AI của gói phải từ 0 đến 100.000.000.");
    }
}
