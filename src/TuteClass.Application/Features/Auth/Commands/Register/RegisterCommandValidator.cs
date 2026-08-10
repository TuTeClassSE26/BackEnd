using FluentValidation;

namespace TuteClass.Application.Features.Auth.Commands.Register;

public sealed class RegisterCommandValidator : AbstractValidator<RegisterCommand>
{
    public RegisterCommandValidator()
    {
        RuleFor(x => x.FullName)
            .NotEmpty()
            .MaximumLength(255);

        RuleFor(x => x.Email)
            .NotEmpty()
            .EmailAddress()
            .MaximumLength(255);

        RuleFor(x => x.Password)
            .NotEmpty()
            .MinimumLength(8)
            .MaximumLength(128);

        RuleFor(x => x.Role)
            .Must(role => string.IsNullOrWhiteSpace(role) ||
                          role.Equals("Student", StringComparison.OrdinalIgnoreCase) ||
                          role.Equals("Teacher", StringComparison.OrdinalIgnoreCase))
            .WithMessage("Role must be 'Student' or 'Teacher'. Self-registration as Admin is not permitted.");
    }
}
