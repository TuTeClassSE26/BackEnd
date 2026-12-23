using FluentValidation;
using TuteClass.Application.Services.Auth.Models;

namespace TuteClass.Application.Services.Auth.Validators;

public sealed class RegisterValidator : AbstractValidator<RegisterInput>
{
    public RegisterValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(255);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(255);
        RuleFor(x => x.Password).NotEmpty().MinimumLength(8).MaximumLength(128);
        RuleFor(x => x.Role)
            .Must(role => string.IsNullOrWhiteSpace(role) ||
                          role.Equals("Student", StringComparison.OrdinalIgnoreCase) ||
                          role.Equals("Teacher", StringComparison.OrdinalIgnoreCase))
            .WithMessage("Role must be 'Student' or 'Teacher'. Self-registration as Admin is not permitted.");
    }
}

public sealed class LoginValidator : AbstractValidator<LoginInput>
{
    public LoginValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress();
        RuleFor(x => x.Password).NotEmpty();
    }
}

public sealed class RefreshTokenValidator : AbstractValidator<RefreshTokenInput>
{
    public RefreshTokenValidator()
    {
        RuleFor(x => x.RefreshToken).NotEmpty();
    }
}

public sealed class LogoutValidator : AbstractValidator<LogoutInput>
{
    public LogoutValidator()
    {
        RuleFor(x => x.RefreshToken).NotEmpty();
    }
}

public sealed class RequestEmailVerificationValidator : AbstractValidator<RequestEmailVerificationInput>
{
    public RequestEmailVerificationValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(255);
    }
}

public sealed class VerifyEmailValidator : AbstractValidator<VerifyEmailInput>
{
    public VerifyEmailValidator()
    {
        RuleFor(x => x.Token).NotEmpty().MaximumLength(512);
    }
}

public sealed class ForgotPasswordValidator : AbstractValidator<ForgotPasswordInput>
{
    public ForgotPasswordValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(255);
    }
}

public sealed class ResetPasswordValidator : AbstractValidator<ResetPasswordInput>
{
    public ResetPasswordValidator()
    {
        RuleFor(x => x.Otp)
            .NotEmpty()
            .Matches(@"^\d{6}$")
            .WithMessage("Password reset OTP must be a 6-digit code.");
        RuleFor(x => x.NewPassword).NotEmpty().MinimumLength(8).MaximumLength(128);
    }
}

public sealed class GoogleLoginValidator : AbstractValidator<GoogleLoginInput>
{
    public GoogleLoginValidator()
    {
        RuleFor(x => x.IdToken).NotEmpty().MaximumLength(4096);
        RuleFor(x => x.Role)
            .Must(role => string.IsNullOrWhiteSpace(role) ||
                          role.Equals("Student", StringComparison.OrdinalIgnoreCase) ||
                          role.Equals("Teacher", StringComparison.OrdinalIgnoreCase))
            .WithMessage("Role must be 'Student' or 'Teacher'. Google self-registration as Admin is not permitted.");
    }
}
