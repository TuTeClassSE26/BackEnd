using FluentValidation;
using TuteClass.Application.Services.Users.Models;

namespace TuteClass.Application.Services.Users.Validators;

public sealed class UpdateTeacherBankValidator : AbstractValidator<UpdateTeacherBankInput>
{
    public UpdateTeacherBankValidator()
    {
        RuleFor(x => x.BankAccountNumber)
            .MaximumLength(50)
            .When(x => !string.IsNullOrWhiteSpace(x.BankAccountNumber));

        RuleFor(x => x.BankName)
            .MaximumLength(100)
            .When(x => !string.IsNullOrWhiteSpace(x.BankName));

        RuleFor(x => x.BankAccountHolderName)
            .MaximumLength(255)
            .When(x => !string.IsNullOrWhiteSpace(x.BankAccountHolderName));
    }
}
