using FluentValidation;

namespace TuteClass.Application.Features.Auth.Commands.RequestEmailVerification;

public sealed class RequestEmailVerificationValidator : AbstractValidator<RequestEmailVerificationCommand>
{
    public RequestEmailVerificationValidator()
    {
        RuleFor(x => x.Email)
            .NotEmpty()
            .EmailAddress()
            .MaximumLength(255);
    }
}
