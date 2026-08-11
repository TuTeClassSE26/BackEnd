using System.Text.RegularExpressions;
using FluentValidation;
using TuteClass.Application.Services.Users.Models;

namespace TuteClass.Application.Services.Users.Validators;

public sealed class ChangePasswordValidator : AbstractValidator<ChangePasswordInput>
{
    private static readonly Regex HasUpper = new(@"\p{Lu}", RegexOptions.Compiled);
    private static readonly Regex HasLower = new(@"\p{Ll}", RegexOptions.Compiled);
    private static readonly Regex HasDigit = new(@"\p{N}", RegexOptions.Compiled);
    private static readonly Regex HasSpecial = new(@"[^\p{L}\p{N}\s]", RegexOptions.Compiled);
    private static readonly Regex HasWhitespaceOrControl = new(@"[\s\p{Cc}\p{Cf}]", RegexOptions.Compiled);

    public ChangePasswordValidator()
    {
        RuleFor(x => x.CurrentPassword)
            .NotEmpty();

        RuleFor(x => x.CurrentRefreshToken)
            .NotEmpty()
            .WithMessage("Current refresh token is required to keep this device signed in.");

        RuleFor(x => x.NewPassword)
            .NotEmpty()
            .MinimumLength(8)
            .MaximumLength(100)
            .Must(password => !HasWhitespaceOrControl.IsMatch(password))
            .WithMessage("Password must not contain whitespace or control characters.")
            .Must(password => HasUpper.IsMatch(password))
            .WithMessage("Password must contain at least one uppercase letter.")
            .Must(password => HasLower.IsMatch(password))
            .WithMessage("Password must contain at least one lowercase letter.")
            .Must(password => HasDigit.IsMatch(password))
            .WithMessage("Password must contain at least one digit.")
            .Must(password => HasSpecial.IsMatch(password))
            .WithMessage("Password must contain at least one special character.")
            .NotEqual(x => x.CurrentPassword)
            .WithMessage("New password must be different from the current password.");
    }
}
