using FluentValidation;
using TuteClass.Application.Services.Subscriptions.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Subscriptions.Validators;

public sealed class CreateSubscriptionOrderValidator : AbstractValidator<CreateSubscriptionOrderInput>
{
    public CreateSubscriptionOrderValidator()
    {
        RuleFor(x => x.PlanCode).IsInEnum().NotEqual(ServicePlanCode.Free);
        RuleFor(x => x.RequestId).NotEmpty();
    }
}
